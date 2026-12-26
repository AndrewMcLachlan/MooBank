import type { PropsWithChildren } from "react";
import { describe, it, expect, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { LinkProvider } from "@andrewmclachlan/moo-ds";
import { useInvestmentPerformance } from "../-hooks/useInvestmentPerformance";
import { PerformancePage } from "./PerformancePage";

vi.mock("@andrewmclachlan/moo-app", async (importOriginal) => ({
    ...await importOriginal<typeof import("@andrewmclachlan/moo-app")>(),
    Page: ({ children }: PropsWithChildren) => <main>{children}</main>,
}));
vi.mock("../-hooks/useInvestmentPerformance", () => ({ useInvestmentPerformance: vi.fn() }));

const wrapper = ({ children }: PropsWithChildren) => (
    <LinkProvider LinkComponent={({ children: content }) => <a>{content}</a>} NavLinkComponent={({ children: content }) => <a>{content}</a>}>
        {children}
    </LinkProvider>
);

describe("PerformancePage", () => {
    it("offers to try again when the report fails to load", async () => {
        const retry = vi.fn();
        vi.mocked(useInvestmentPerformance).mockReturnValue({ report: undefined, latestReport: undefined, financialYear: undefined, isError: true, isUpdating: false, retry });
        render(<PerformancePage search={{ period: "FiveYears", basis: "Real" }} onSearchChange={vi.fn()} />, { wrapper });

        expect(screen.getByText("Unable to load investment performance")).toBeInTheDocument();
        await userEvent.click(screen.getByRole("button", { name: "Try again" }));

        expect(retry).toHaveBeenCalledOnce();
    });
});
