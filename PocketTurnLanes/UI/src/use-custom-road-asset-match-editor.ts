import { useCallback, useEffect, useMemo, useState } from "react";
import { useValue } from "cs2/api";
import type { Localization } from "cs2/l10n";
import {
    customRoadAssetMatchStateBinding,
    deleteCustomRoadAssetMatch,
    parseMatchState,
    searchCustomRoadAssetSources,
    searchCustomRoadAssetTargets,
    selectCustomRoadAssetSource,
    setCustomRoadAssetMatch,
    toolEnabledBinding,
} from "./custom-road-asset-match-api";
import {
    findRuleForSource,
    getDefaultSourceFeatureMask,
    getDisabledSourceFeatureMask,
    getRuleSourceFeatureMask,
    hasSourceFeature,
    isSameOption,
    localizeRoad,
    normalizeSourceFeatureMaskForSource,
    sortRoadAssetOptions,
    sortRoadAssetRules,
    sourceFeatureMasks,
} from "./custom-road-asset-match-model";
import type { RoadAssetOption, RoadAssetRule } from "./custom-road-asset-match-types";

export function useCustomRoadAssetMatchEditor(localization: Localization) {
    const toolEnabled = useValue(toolEnabledBinding);
    const stateJson = useValue(customRoadAssetMatchStateBinding);
    const rules = useMemo(() => parseMatchState(stateJson).rules ?? [], [stateJson]);
    const [editing, setEditing] = useState(false);
    const [sourceOptions, setSourceOptions] = useState<RoadAssetOption[]>([]);
    const [targetOptions, setTargetOptions] = useState<RoadAssetOption[]>([]);
    const [selectedSource, setSelectedSource] = useState<RoadAssetOption | null>(null);
    const [selectedSourceFeatureMask, setSelectedSourceFeatureMask] = useState(sourceFeatureMasks.none);
    const [selectedTarget, setSelectedTarget] = useState<RoadAssetOption | null>(null);

    // Language changes affect presentation only. Keep requests and rule selection keyed by prefab.
    const localized = useCallback((road: RoadAssetOption) => localizeRoad(road, localization), [localization]);
    const sortedSources = useMemo(() => sortRoadAssetOptions(sourceOptions.map(localized)), [sourceOptions, localized]);
    const sortedTargets = useMemo(() => sortRoadAssetOptions(targetOptions.map(localized)), [targetOptions, localized]);
    const sortedRules = useMemo(() => sortRoadAssetRules(rules.map(rule => ({
        ...rule, source: localized(rule.source), target: localized(rule.target),
    }))), [rules, localized]);

    const loadSources = useCallback(async () => {
        setSourceOptions(await searchCustomRoadAssetSources());
    }, []);

    const loadTargets = useCallback(async (source: RoadAssetOption, sourceFeatureMask: number) => {
        setTargetOptions(await searchCustomRoadAssetTargets(source, sourceFeatureMask));
    }, []);

    useEffect(() => {
        if (toolEnabled) {
            return;
        }

        setEditing(false);
        setSelectedSource(null);
        setSelectedSourceFeatureMask(sourceFeatureMasks.none);
        setSelectedTarget(null);
        setSourceOptions([]);
        setTargetOptions([]);
    }, [toolEnabled]);

    useEffect(() => {
        const currentRule = findRuleForSource(rules, selectedSource, selectedSourceFeatureMask);
        if (!currentRule) {
            if (selectedTarget) {
                setSelectedTarget(null);
            }

            return;
        }

        if (!isSameOption(currentRule.target, selectedTarget)) {
            setSelectedTarget(currentRule.target);
        }
    }, [rules, selectedSource, selectedSourceFeatureMask, selectedTarget]);

    const openEditor = useCallback(() => {
        setEditing(true);
        if (!editing) {
            void loadSources();
        }
    }, [editing, loadSources]);

    const toggleEditing = useCallback(() => {
        if (editing) {
            setEditing(false);
            return;
        }

        openEditor();
    }, [editing, openEditor]);

    const selectSource = useCallback(async (source: RoadAssetOption, mask: number) => {
        setSelectedSource(source);
        setSelectedSourceFeatureMask(mask);
        setSelectedTarget(findRuleForSource(rules, source, mask)?.target ?? null);
        const response = await selectCustomRoadAssetSource(source, mask);
        setTargetOptions(response.targets ?? []);
    }, [rules]);

    const selectSourceFromDropdown = useCallback((source: RoadAssetOption) => {
        const sourceChanged = !isSameOption(source, selectedSource);
        const sourceFeatureMask = sourceChanged
            ? getDefaultSourceFeatureMask(source)
            : normalizeSourceFeatureMaskForSource(selectedSourceFeatureMask, source);
        void selectSource(source, sourceFeatureMask);
    }, [selectSource, selectedSource, selectedSourceFeatureMask]);

    const selectTarget = useCallback(async (target: RoadAssetOption) => {
        if (!selectedSource) {
            return;
        }

        setSelectedTarget(target);
        // A legacy rule can still occupy its original key while a more specific target is unavailable.
        const current = findRuleForSource(rules, selectedSource, selectedSourceFeatureMask);
        const storedMask = current?.sourceFeatureMask ?? selectedSourceFeatureMask;
        const directionChanged = hasSourceFeature(storedMask ^ selectedSourceFeatureMask, sourceFeatureMasks.reverse);
        await setCustomRoadAssetMatch(selectedSource, target, directionChanged ? selectedSourceFeatureMask : storedMask);
    }, [rules, selectedSource, selectedSourceFeatureMask]);

    const editRule = useCallback((rule: RoadAssetRule) => {
        openEditor();
        void selectSource(rule.source, getRuleSourceFeatureMask(rule));
    }, [openEditor, selectSource]);

    const deleteRule = useCallback(async (rule: RoadAssetRule) => {
        const mask = getRuleSourceFeatureMask(rule);
        await deleteCustomRoadAssetMatch(rule.source, rule.sourceFeatureMask ?? mask);
        if (isSameOption(selectedSource, rule.source) && selectedSourceFeatureMask === mask) {
            setSelectedTarget(null);
        }
    }, [selectedSource, selectedSourceFeatureMask]);

    const setSelectedSourceFeature = useCallback((featureMask: number, checked: boolean) => {
        if (hasSourceFeature(getDisabledSourceFeatureMask(selectedSource), featureMask)) {
            return;
        }

        const nextFeatureMask = normalizeSourceFeatureMaskForSource(
            checked
                ? selectedSourceFeatureMask | featureMask
                : selectedSourceFeatureMask & ~featureMask,
            selectedSource
        );
        setSelectedSourceFeatureMask(nextFeatureMask);
        setSelectedTarget(findRuleForSource(rules, selectedSource, nextFeatureMask)?.target ?? null);
        if (selectedSource) {
            void loadTargets(selectedSource, nextFeatureMask);
        }
    }, [loadTargets, rules, selectedSource, selectedSourceFeatureMask]);

    return {
        toolEnabled, editing, sortedRules, sourceOptions: sortedSources, targetOptions: sortedTargets,
        selectedSource: selectedSource && localized(selectedSource),
        selectedSourceFeatureMask,
        selectedTarget: selectedTarget && localized(selectedTarget),
        toggleEditing, selectSourceFromDropdown, setSelectedSourceFeature,
        selectTarget, editRule, deleteRule,
    };
}
