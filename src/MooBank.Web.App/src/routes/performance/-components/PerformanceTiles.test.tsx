import type { PropsWithChildren } from "react";
import { describe, it, expect } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { LinkProvider, ThemeProvider } from "@andrewmclachlan/moo-ds";
import type { PerformanceSummary } from "api/types.gen";
import { PerformanceTiles } from "./PerformanceTiles";

const summary = (over: Partial<PerformanceSummary> = {}): PerformanceSummary => ({
    class: "Cash",
    start: "2021-06-30",
    end: "2026-06-30",
    value: 84200,
    netPutIn: 86900,
    gain: -2700,
    timeWeighted: -0.009,
    moneyWeighted: -0.007,
    isAnnualised: true,
    interest: 0,
    dividends: 0,
    dividendsReinvested: 0,
    notMeasured: 0,
    ...over,
});

const wrapper = ({ children }: PropsWithChildren) => (
    <LinkProvider LinkComponent={({ children: content }) => <a>{content}</a>} NavLinkComponent={({ children: content }) => <a>{content}</a>}>
        <ThemeProvider>{children}</ThemeProvider>
    </LinkProvider>
);

const renderTiles = (classes: PerformanceSummary[], total = summary({ class: null })) =>
    render(<PerformanceTiles classes={classes} total={total} basis="Real" currencyCode="AUD" />, { wrapper });

const tile = (name: string) => within(screen.getByRole("group", { name }));

describe("PerformanceTiles", () => {
    it("shows the returns, amounts and end date", () => {
        renderTiles([summary()]);

        const cash = tile("Cash");
        expect(cash.getByText("-0.9%")).toBeInTheDocument();
        expect(cash.getByText("p.a. real")).toBeInTheDocument();
        expect(cash.getByText("to 30 Jun 2026")).toBeInTheDocument();
        expect(cash.getByText("-0.7% p.a. real")).toBeInTheDocument();
        expect(cash.getByText("$84,200")).toBeInTheDocument();
        expect(cash.getByText("$86,900")).toBeInTheDocument();
        expect(cash.getByText("-$2,700")).toHaveClass("negative");
    });

    it("gives each tile its own top border colour", () => {
        renderTiles([summary()]);

        const colours = screen.getAllByRole("group").map(t => t.style.getPropertyValue("--kpi-bar"));
        expect(colours.every(c => c)).toBe(true);
        expect(new Set(colours).size).toBe(4);
    });

    it("doesn't call a return for part of a year p.a.", () => {
        renderTiles([summary({ isAnnualised: false })]);

        expect(tile("Cash").getByText("real, total")).toBeInTheDocument();
        expect(tile("Cash").queryByText(/p\.a\./)).toBeNull();
    });

    it("shows what isn't measured only when there is some", () => {
        renderTiles([summary({ notMeasured: 1500 }), summary({ class: "Shares" })]);

        expect(tile("Cash").getByText("Not measured: $1,500")).toBeInTheDocument();
        expect(tile("Shares").queryByText(/Not measured/)).toBeNull();
    });

    it("shows a dash for returns that couldn't be calculated", () => {
        renderTiles([summary({ timeWeighted: null, moneyWeighted: null })]);

        expect(tile("Cash").getAllByText("-")).toHaveLength(2);
        expect(tile("Cash").queryByText(/p\.a\./)).toBeNull();
    });

    it("keeps all four tiles when a class is missing", () => {
        renderTiles([summary()]);

        expect(screen.getAllByRole("group")).toHaveLength(4);
        expect(tile("Super").getAllByText("-")).toHaveLength(5);
        expect(tile("All investments").getByText("$84,200")).toBeInTheDocument();
    });

    it("doesn't colour a return that rounds to zero", () => {
        renderTiles([summary({ timeWeighted: -0.0004, gain: -0.3 })]);

        expect(tile("Cash").getByText("0.0%")).not.toHaveClass("negative");
        expect(tile("Cash").getByText("$0")).not.toHaveClass("negative");
    });

    it("shows dashes for a class with nothing measured", () => {
        renderTiles([summary({ start: null, end: null, value: 0, netPutIn: null, gain: null, timeWeighted: null, moneyWeighted: null, notMeasured: 900 })]);

        expect(tile("Cash").getAllByText("-")).toHaveLength(5);
        expect(tile("Cash").getByText("Not measured: $900")).toBeInTheDocument();
    });
});
