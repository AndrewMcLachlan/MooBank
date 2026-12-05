import { describe, it, expect } from "vitest";
import { validatePlanSearch } from "./planSearch";

describe("validatePlanSearch", () => {
    it("keeps a string plan id", () => {
        expect(validatePlanSearch({ plan: "abc-123" })).toEqual({ plan: "abc-123" });
    });

    it("drops a numeric plan", () => {
        expect(validatePlanSearch({ plan: 5 })).toEqual({ plan: undefined });
    });

    it("drops an empty plan", () => {
        expect(validatePlanSearch({ plan: "" })).toEqual({ plan: undefined });
    });

    it("drops an absent plan", () => {
        expect(validatePlanSearch({})).toEqual({ plan: undefined });
    });
});
