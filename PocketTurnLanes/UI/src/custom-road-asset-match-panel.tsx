import { useCallback } from "react";
import { useLocalization } from "cs2/l10n";
import {
    Button,
    Panel,
    PanelSection,
    PanelSectionRow,
    Scrollable,
} from "cs2/ui";
import { toggleTool } from "./custom-road-asset-match-api";
import { useCustomRoadAssetMatchEditor } from "./use-custom-road-asset-match-editor";
import {
    canShowPublicTransportSourceFeature,
    canShowReverseSourceFeature,
    canShowTramSourceFeature,
    getDisabledSourceFeatureMask,
    getRuleKey,
} from "./custom-road-asset-match-model";
import {
    customRoadAssetIcons,
    DropdownField,
    joinClasses,
    RoadAssetDropdown,
    RoadAssetRuleCard,
    SourceFeatureCheckboxRow,
} from "./custom-road-asset-match-components";
import type { PanelProps } from "./custom-road-asset-match-types";
import styles from "./custom-road-asset-match-panel.module.scss";

export function CustomRoadAssetMatchPanel({ vanilla }: PanelProps): JSX.Element | null {
    const localization = useLocalization();
    const {
        toolEnabled, editing, sortedRules, sourceOptions, targetOptions,
        selectedSource, selectedSourceFeatureMask, selectedTarget,
        toggleEditing, selectSourceFromDropdown, setSelectedSourceFeature,
        selectTarget, editRule, deleteRule,
    } = useCustomRoadAssetMatchEditor(localization);
    const t = useCallback((id: string, fallback: string) => {
        return localization.translate(`${__MOD_ID__}.UI.CustomRoadAssetMatches.${id}`, fallback) ?? fallback;
    }, [localization]);

    if (!toolEnabled) {
        return null;
    }

    return (
        <Panel
            draggable={true}
            initialPosition={{ x: 0.72, y: 0.2 }}
            className={joinClasses(vanilla.selectedInfoPanelClasses?.selectedInfoPanel, styles.panelBounds)}
            theme={vanilla.selectedInfoPanelTheme ?? vanilla.panelTheme}
            onClose={toggleTool}
            header={t("Title", "Road Asset Matches")}
        >
            {!editing ? (
                <PanelSectionRow
                    disableFocus
                    right={
                        <Button
                            variant="icon"
                            src={customRoadAssetIcons.configure}
                            tooltipLabel={t("EditMatches", "Edit matches")}
                            onSelect={toggleEditing}
                        />
                    }
                />
            ) : (
                <div className={styles.editorList}>
                    <DropdownField
                        label={t("Source", "Source")}
                        action={
                            <Button
                                variant="icon"
                                src={customRoadAssetIcons.collapse}
                                className={styles.editorCollapseButton}
                                tooltipLabel={t("CloseEditor", "Close editor")}
                                onSelect={toggleEditing}
                            />
                        }
                    >
                        <div className={styles.sourceEditorControl}>
                            <RoadAssetDropdown
                                options={sourceOptions}
                                selected={selectedSource}
                                placeholder={t("SourcePlaceholder", "Select source road")}
                                emptyText={t("NoSources", "No matching source roads.")}
                                theme={vanilla.dropdownTheme}
                                onSelect={selectSourceFromDropdown}
                            />
                            {selectedSource ? (
                                <SourceFeatureCheckboxRow
                                    vanilla={vanilla}
                                    sourceFeatureMask={selectedSourceFeatureMask}
                                    disabledFeatureMask={getDisabledSourceFeatureMask(selectedSource)}
                                    showTram={canShowTramSourceFeature(
                                        selectedSource,
                                        selectedSourceFeatureMask
                                    )}
                                    showPublicTransport={canShowPublicTransportSourceFeature(
                                        selectedSource,
                                        selectedSourceFeatureMask
                                    )}
                                    tramTooltip={t("SourceFeatureTramTooltip", "Tram tracks")}
                                    publicTransportTooltip={t(
                                        "SourceFeaturePublicTransportTooltip",
                                        "Public transport lanes"
                                    )}
                                    reverseTooltip={t("SourceFeatureReverseTooltip", "Reverse direction")}
                                    showReverse={canShowReverseSourceFeature(
                                        selectedSource,
                                        selectedSourceFeatureMask
                                    )}
                                    onCheckedChange={setSelectedSourceFeature}
                                />
                            ) : null}
                        </div>
                    </DropdownField>
                    <DropdownField label={t("Target", "Target")}>
                        <RoadAssetDropdown
                            options={targetOptions}
                            selected={selectedTarget}
                            placeholder={selectedSource
                                ? t("TargetPlaceholder", "Select compatible target")
                                : t("TargetNeedsSource", "Select a source first")}
                            emptyText={selectedSource
                                ? t("NoTargets", "No compatible target roads.")
                                : t("TargetNeedsSource", "Select a source first")}
                            disabled={!selectedSource}
                            theme={vanilla.dropdownTheme}
                            onSelect={(option) => void selectTarget(option)}
                        />
                    </DropdownField>
                </div>
            )}

            {sortedRules.length === 0 ? (
                <PanelSection>
                    <PanelSectionRow left={t("NoRules", "No custom rules. Default matching rules are used.")} disableFocus />
                </PanelSection>
            ) : (
                <Scrollable
                    vertical
                    trackVisibility="scrollable"
                    className={joinClasses(
                        vanilla.selectedInfoPanelClasses?.scrollable,
                        vanilla.activeInfoviewPanelClasses?.infomodesPanel,
                        styles.ruleList
                    )}
                >
                    <div className={styles.ruleListLabel}>
                        {t("Rules", "Rules")}
                    </div>
                    {sortedRules.map((rule) => (
                        <RoadAssetRuleCard
                            key={getRuleKey(rule)}
                            rule={rule}
                            vanilla={vanilla}
                            deleteTooltip={t("DeleteMatch", "Delete match")}
                            onSelect={() => editRule(rule)}
                            onDelete={() => void deleteRule(rule)}
                        />
                    ))}
                </Scrollable>
            )}
        </Panel>
    );
}
