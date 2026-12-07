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
    const rule = { source, target, sourceFeatureMask: 5 };
    const bindings = {
        bindValue: (_, name) => name,
        call: async (_, name, ...args) => {
            calls.push([name, ...args]);
            return JSON.stringify({ items: [source], targets: [target], rules: [rule] });
        },
        useValue: name => name === "ToolEnabled" ? true : JSON.stringify({ rules: [rule] }),
    };
    const api = load("custom-road-asset-match-api", {
        "./custom-road-asset-match-model": model, "cs2/api": bindings,
    });
    // Exercise handlers with retained state. Effects and rendering require the in-game panel.
    const state = [];
    let cursor;
    const { useCustomRoadAssetMatchEditor } = load("use-custom-road-asset-match-editor", {
        "./custom-road-asset-match-model": model, "./custom-road-asset-match-api": api,
        "cs2/api": bindings,
        react: {
            useMemo: f => f(), useCallback: f => f, useEffect: () => {},
            useState(initial) {
                const index = cursor++;
                if (index === state.length) state.push(initial);
                return [state[index], value => { state[index] = value; }];
            },
        },
    });
    const render = () => { cursor = 0; return useCustomRoadAssetMatchEditor(); };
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

test("binding names, parameter order, response sorting and invalid JSON fallback", async () => {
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
    assert.equal((await api.searchCustomRoadAssetSources())[0].prefabName, "A");
    assert.equal((await api.selectCustomRoadAssetSource(source, 5)).targets[0].prefabName, "A");
    assert.equal((await api.searchCustomRoadAssetTargets(source, 5))[0].prefabName, "A");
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
