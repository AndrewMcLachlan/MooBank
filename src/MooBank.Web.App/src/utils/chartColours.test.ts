import { createElement } from "react";
import type { PropsWithChildren } from "react";
import { describe, it, expect, beforeEach } from "vitest";
import { renderHook } from "@testing-library/react";
import { ThemeProvider } from "@andrewmclachlan/moo-ds";
import { overUnderBudgetColours, useChartColours } from "utils/chartColours";

describe("useChartColours", () => {
    beforeEach(() => { localStorage.clear(); });

    it.each([
        ["light", { Cash: "#257de0", Shares: "#f47230", Super: "#00b894" }],
        ["light red", { Cash: "#257de0", Shares: "#f47230", Super: "#00b894" }],
        ["dark", { Cash: "#338ced", Shares: "#e76624", Super: "#00a888" }],
        ["dark blue", { Cash: "#338ced", Shares: "#e76624", Super: "#00a888" }],
    ])("gives the investment classes their colours in the %s theme", (theme, expected) => {
        const wrapper = ({ children }: PropsWithChildren) => createElement(ThemeProvider, { defaultTheme: { name: theme, theme } }, children);

        expect(renderHook(() => useChartColours(), { wrapper }).result.current.investmentClasses).toEqual(expected);
    });
});

const colours = { income: "green", expenses: "red" };

describe("overUnderBudgetColours", () => {
    it("returns the expenses colour when the actual exceeds the budgeted amount", () => {
        expect(overUnderBudgetColours([100], [80], colours)).toEqual(["red"]);
    });

    it("returns the income colour when the actual is under the budgeted amount", () => {
        expect(overUnderBudgetColours([40], [80], colours)).toEqual(["green"]);
    });

    it("returns the income colour when the actual exactly equals the budgeted amount", () => {
        expect(overUnderBudgetColours([50], [50], colours)).toEqual(["green"]);
    });

    it("compares the absolute value of the actual against the budgeted amount", () => {
        expect(overUnderBudgetColours([-100], [80], colours)).toEqual(["red"]);
        expect(overUnderBudgetColours([-40], [80], colours)).toEqual(["green"]);
    });

    it("treats a missing budgeted entry as 0", () => {
        expect(overUnderBudgetColours([0, -5], [80], colours)).toEqual(["green", "red"]);
    });

    it("maps each actual/budgeted pair independently across the arrays", () => {
        expect(overUnderBudgetColours([100, 50, 50], [80, 50, 60], colours)).toEqual(["red", "green", "green"]);
    });
});
