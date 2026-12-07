import type { ModRegistrar } from "cs2/modding";

const validateExportTypes = (): Promise<{ default: ModRegistrar }> => {
    // only default export is processed by the UI, any named exports will be ignored.
    return import("../src/index");
};

export default validateExportTypes;
