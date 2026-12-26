import type { PropsWithChildren } from "react";
import { describe, it, expect } from "vitest";
import { render, screen, within } from "@testing-library/react";
import { LinkProvider } from "@andrewmclachlan/moo-ds";
import type { InstrumentPerformance, PerformanceSummary } from "api/types.gen";
import { InstrumentTable } from "./InstrumentTable";

const instrument = (over: Partial<InstrumentPerformance> = {}): InstrumentPerformance => ({
    id: "1",
    name: "VAS",
    class: "Shares",
    currency: "AUD",
    isMeasured: true,
    start: "2021-06-30",
    end: "2026-06-30",
    value: 128900,
    netPutIn: 101200,
    gain: 27700,
    timeWeighted: 0.069,
    moneyWeighted: 0.056,
    isAnnualised: true,
    interest: 0,
    dividends: 1000,
    dividendsReinvested: 620,
    ...over,
});

const shares: PerformanceSummary = { ...instrument(), class: "Shares", value: 212500, notMeasured: 0 };

const wrapper = ({ children }: PropsWithChildren) => (
    <LinkProvider LinkComponent={({ children: content }) => <a>{content}</a>} NavLinkComponent={({ children: content }) => <a>{content}</a>}>
        {children}
    </LinkProvider>
);

const renderTable = (instruments: InstrumentPerformance[], classes: PerformanceSummary[] = []) =>
    render(<InstrumentTable instruments={instruments} classes={classes} currencyCode="AUD" />, { wrapper });

const cells = (name: string) => within(screen.getByRole("row", { name: new RegExp(`^${name}`) })).getAllByRole("cell").map(c => c.textContent);

describe("InstrumentTable", () => {
    it("has the approved columns", () => {
        renderTable([instrument()]);

        expect(screen.getAllByRole("columnheader").map(h => h.textContent)).toEqual(["Instrument", "Value", "Net put in", "Gain", "Your return", "Asset return", "Income", "To"]);
    });

    it("shows a measured instrument's figures", () => {
        renderTable([instrument()]);

        expect(cells("VAS")).toEqual(["VAS", "$128,900", "$101,200", "$27,700", "+5.6% p.a.", "+6.9% p.a.", "$1,000 (62% reinvested)", "30 Jun 2026"]);
    });

    it("heads each group with its class figures", () => {
        renderTable([instrument()], [shares]);

        expect(cells("Shares")[1]).toBe("$212,500");
    });

    it("shows interest for savings and no income for super", () => {
        renderTable([
            instrument({ id: "2", name: "Saver", class: "Cash", interest: 740, dividends: 0, dividendsReinvested: 0 }),
            instrument({ id: "3", name: "Retirement", class: "Super", dividends: 0, dividendsReinvested: 0 }),
        ]);

        expect(cells("Saver")[6]).toBe("$740");
        expect(cells("Retirement")[6]).toBe("-");
    });

    it("greys out only the instruments that can't be measured", () => {
        renderTable([instrument(), instrument({ id: "2", name: "Unlisted", isMeasured: false, start: null, end: null })]);

        expect(screen.getByRole("row", { name: /^Unlisted/ })).toHaveClass("performance-unmeasured");
        expect(screen.getByRole("row", { name: /^VAS/ })).not.toHaveClass("performance-unmeasured");
    });

    it("shows a value-only instrument in its own currency, with dashes for the rest", () => {
        renderTable([instrument({ name: "London Saver", class: "Cash", currency: "GBP", isMeasured: false, start: null, end: null, value: 5000, netPutIn: null, gain: null, timeWeighted: null, moneyWeighted: null, isAnnualised: false, dividends: 0, dividendsReinvested: 0 })]);

        expect(cells("London Saver")).toEqual(["London Saver", "£5,000", "-", "-", "-", "-", "-", "-"]);
    });
});
