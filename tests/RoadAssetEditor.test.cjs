// Run from the solution root with node --test tests/RoadAssetEditor.test.cjs.
const test = require("node:test");
const assert = require("node:assert/strict");
const { readFileSync } = require("node:fs");
const { createRequire } = require("node:module");
const path = require("node:path");
const ui = path.resolve(__dirname, "../PocketTurnLanes/UI");
const ts = createRequire(path.join(ui, "package.json"))("typescript");

// Use the project's compiler and inject only the game's external bindings.
function load(name, imports = {}) {
    const source = readFileSync(path.join(ui, "src", name + ".ts"), "utf8");
    const { outputText } = ts.transpileModule(source, {
        compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2020 },
    });
    const exports = {};
    const resolve = id => {
        assert.ok(Object.hasOwn(imports, id), "Unexpected runtime import " + id);
        return imports[id];
    };
    new Function("exports", "require", "__MOD_ID__", outputText)(exports, resolve, "DedicatedTurnLanesDev");
    return exports;
}

const model = load("custom-road-asset-match-model");
const road = (prefabName, props = {}) => ({ prefabName, summary: "", ...props });

test("all panel translation calls have matching English entries and fallbacks", () => {
    const panel = readFileSync(path.join(ui, "src/custom-road-asset-match-panel.tsx"), "utf8");
    const english = JSON.parse(readFileSync(path.join(ui, "../L10N/lang/en-US.json"), "utf8"));
    const calls = [...panel.matchAll(/\bt\(\s*"([^"]+)",\s*"([^"]+)"/g)];
    assert.ok(calls.length > 0);
    assert.equal(calls.length, [...panel.matchAll(/\bt\(/g)].length);
    for (const [, key, text] of calls) {
        assert.equal(english["{ModId}.UI.CustomRoadAssetMatches." + key], text, key);
    }
});

test("mandatory transport, optional and forced reverse, unknown bits and legacy availability", () => {
    for (const hasTram of [false, true]) {
        for (const hasPublicTransport of [false, true]) {
            for (const forward of [undefined, false, true]) {
                for (const reverse of [undefined, false, true]) {
                    const source = road("A", { hasTram, hasPublicTransport,
                        hasForwardTargetCandidates: forward, hasReverseTargetCandidates: reverse });
                    const fixed = Number(hasTram) + 2 * Number(hasPublicTransport) +
                        (reverse === true && forward === false ? 4 : 0);
                    assert.equal(model.getDefaultSourceFeatureMask(source), fixed);
                    assert.equal(model.getDisabledSourceFeatureMask(source), fixed);
                    for (let mask = 0; mask < 16; mask++) {
                        const allowed = reverse === true || (reverse === undefined && forward !== true);
                        const expected = (mask | fixed) & (allowed ? 7 : 3);
                        assert.equal(model.normalizeSourceFeatureMaskForSource(mask, source), expected);
                    }
                }
            }
        }
    }
});

test("editor events make one request each and preserve mandatory features", async () => {
    const calls = [];
    const source = road("S", { hasTram: true, hasReverseTargetCandidates: true });
    const target = road("T");
    let rule = { source, target, sourceFeatureMask: 5 };
    const bindings = {
        bindValue: (_, name) => name,
        call: async (_, name, ...args) => {
            calls.push([name, ...args]);
            return JSON.stringify({ items: [source], targets: [target], rules: [rule] });
        },
        useValue: name => name === "ToolEnabled" ? true : JSON.stringify({ rules: [rule] }),
    };
    const render = createEditor(bindings);
    render().toggleEditing();
    render().selectSourceFromDropdown(source);
    render().setSelectedSourceFeature(1, false);
    assert.equal(render().selectedSourceFeatureMask, 1);
    render().setSelectedSourceFeature(4, true);
    assert.equal(render().selectedTarget.prefabName, "T");
    await render().selectTarget(target);
    render().editRule(rule);
    await render().deleteRule(rule);
    assert.equal(render().selectedTarget, null);
    assert.deepEqual(calls, [
        ["SearchCustomRoadAssetSources", ""],
        ["SelectCustomRoadAssetSource", "S", "1"],
        ["SearchCustomRoadAssetTargets", "S", "", "5"],
        ["SetCustomRoadAssetMatch", "S", "T", "5"],
        ["SelectCustomRoadAssetSource", "S", "5"],
        ["DeleteCustomRoadAssetMatch", "S", "5"],
    ]);

    // A hidden tram-specific rule can temporarily prevent migration of a legacy fallback.
    // Display the mandatory tram bit, but edit and delete using the persisted key.
    rule = { source, target, sourceFeatureMask: 0 };
    render().editRule(rule);
    assert.equal(render().selectedSourceFeatureMask, 1);
    await render().selectTarget(road("U"));
    await render().deleteRule(rule);
    assert.deepEqual(calls.slice(-3), [
        ["SelectCustomRoadAssetSource", "S", "1"],
        ["SetCustomRoadAssetMatch", "S", "U", "0"],
        ["DeleteCustomRoadAssetMatch", "S", "0"],
    ]);

    // When only reverse targets are offered, a normalized forward key must not capture a reverse edit.
    rule = { source: { ...source, hasForwardTargetCandidates: false }, target, sourceFeatureMask: 1 };
    render().selectSourceFromDropdown(rule.source);
    await render().selectTarget(road("R"));
    assert.deepEqual(calls.at(-1), ["SetCustomRoadAssetMatch", "S", "R", "5"]);
});

function createEditor(bindings) {
    const api = load("custom-road-asset-match-api", {
        "./custom-road-asset-match-model": model, "cs2/api": bindings,
    });
    // Keep hook state across renders and run effects after the hook returns.
    const state = [];
    const effects = [];
    let cursor;
    function useMemo(create, deps) {
        const index = cursor++;
        const cached = state[index];
        if (!cached || deps.some((dep, i) => dep !== cached.deps[i])) {
            state[index] = { deps, value: create() };
        }
        return state[index].value;
    }
    const { useCustomRoadAssetMatchEditor } = load("use-custom-road-asset-match-editor", {
        "./custom-road-asset-match-model": model, "./custom-road-asset-match-api": api,
        "cs2/api": bindings,
        react: {
            useMemo, useCallback: (f, deps) => useMemo(() => f, deps),
            useEffect: (f, deps) => useMemo(() => effects.push(f), deps),
            useState(initial) {
                const index = cursor++;
                if (index === state.length) state.push(initial);
                return [state[index], value => { state[index] = value; }];
            },
        },
    });
    return localization => {
        cursor = 0;
        const result = useCustomRoadAssetMatchEditor(localization);
        for (const effect of effects.splice(0)) effect();
        return result;
    };
}

test("language changes refresh selected roads, lists and rules without new requests", async () => {
    const source = road("S", { displayNameKeys: ["S", "alias"], hasTram: true });
    const target = road("T", { displayNameKeys: ["T"] });
    const other = road("Other", { displayName: "Mid" });
    const rules = [{ source, target, sourceFeatureMask: 1 }, { source: other, target }];
    const calls = [];
    const render = createEditor({
        bindValue: (_, name) => name,
        useValue: name => name === "ToolEnabled" ? true : JSON.stringify({ rules }),
        call: async (_, name) => {
            calls.push(name);
            return JSON.stringify({ items: [source, other], targets: [other, target] });
        },
    });
    const first = { translate: key => ({ S: "A", alias: "B", T: "Z" })[key] };
    const second = { translate: key => ({ S: " ", alias: "Z", T: "A" })[key] };
    render(first).toggleEditing();
    await new Promise(setImmediate);
    const opened = render(first);
    opened.selectSourceFromDropdown(opened.sourceOptions[0]);
    await new Promise(setImmediate);
    const before = render(first);
    const after = render(second);
    const names = list => list.map(model.getOptionName);
    assert.deepEqual(names(before.sourceOptions), ["A", "Mid"]);
    assert.deepEqual(names(before.targetOptions), ["Mid", "Z"]);
    assert.deepEqual(names(after.sourceOptions), ["Mid", "Z"]);
    assert.deepEqual(names(after.targetOptions), ["A", "Mid"]);
    assert.deepEqual(after.sortedRules.map(r => r.source.prefabName), ["Other", "S"]);
    assert.equal(after.sortedRules[1].target.displayName, "A");
    assert.equal(after.selectedSource.displayName, "Z");
    assert.equal(after.selectedTarget.displayName, "A");
    assert.equal(after.selectedSourceFeatureMask, 1);
    assert.equal(after.editing, true);
    assert.equal(render({ translate: () => null }).selectedSource.displayName, "S");
    assert.equal(render(first).selectedSource.displayName, "A");
    assert.deepEqual(calls, ["SearchCustomRoadAssetSources", "SelectCustomRoadAssetSource"]);
});

test("rule lookup, legacy flags, feature ordering and independent option sorting", () => {
    const source = road("A", { hasTram: true, hasReverseTargetCandidates: true });
    const legacy = { source, sourceIsReversed: true, target: road("Z") };
    const plain = { source, sourceFeatureMask: 0, sourceIsReversed: true, target: road("X") };
    const rules = [legacy, plain];
    assert.equal(model.getRuleKey(legacy), "A:5");
    assert.equal(model.getRuleKey(plain), "A:1");
    assert.equal(model.findRuleForSource(rules, source, 4), legacy);
    assert.equal(model.findRuleForSource(rules, source, 0), plain);
    assert.equal(model.findRuleForSource(rules, road("B"), 0), undefined);
    assert.deepEqual(model.sortRoadAssetRules(rules), [plain, legacy]);
    assert.equal(rules[0], legacy);
    const items = [road("Unknown"), road("Road 10", { summary: "lanes=2/1" }),
        road("Road 2", { forwardRoadLanes: 2, backwardRoadLanes: 1 }),
        road("Last", { totalRoadLanes: 1, summary: "lanes=4/4" })];
    assert.deepEqual(model.sortRoadAssetOptions(items).map(r => r.prefabName),
        ["Last", "Road 2", "Road 10", "Unknown"]);
    assert.equal(items[0].prefabName, "Unknown");
});

test("bindings preserve raw order for localized sorting, parameter order and invalid JSON fallback", async () => {
    const calls = [];
    const api = load("custom-road-asset-match-api", {
        "./custom-road-asset-match-model": model,
        "cs2/api": {
            bindValue: (...args) => args,
            call: async (...args) => {
                calls.push(args);
                const items = [road("B"), road("A")];
                return args[1].startsWith("Search") || args[1].startsWith("Select")
                    ? JSON.stringify({ items, targets: items }) : "bad JSON";
            },
            trigger: (...args) => calls.push(args),
        },
    });
    const id = "DedicatedTurnLanesDev";
    assert.deepEqual(api.toolEnabledBinding, [id, "ToolEnabled", false]);
    assert.deepEqual(api.customRoadAssetMatchStateBinding, [id, "CustomRoadAssetMatchState", "{}"]);
    const source = road("S");
    assert.equal((await api.searchCustomRoadAssetSources())[0].prefabName, "B");
    assert.equal((await api.selectCustomRoadAssetSource(source, 5)).targets[0].prefabName, "B");
    assert.equal((await api.searchCustomRoadAssetTargets(source, 5))[0].prefabName, "B");
    assert.deepEqual(await api.setCustomRoadAssetMatch(source, road("T"), 5), { rules: [] });
    assert.deepEqual(await api.deleteCustomRoadAssetMatch(source, 5), { rules: [] });
    api.toggleTool();
    assert.deepEqual(calls, [
        [id, "SearchCustomRoadAssetSources", ""],
        [id, "SelectCustomRoadAssetSource", "S", "5"],
        [id, "SearchCustomRoadAssetTargets", "S", "", "5"],
        [id, "SetCustomRoadAssetMatch", "S", "T", "5"],
        [id, "DeleteCustomRoadAssetMatch", "S", "5"],
        [id, "ToggleTool"],
    ]);
});
