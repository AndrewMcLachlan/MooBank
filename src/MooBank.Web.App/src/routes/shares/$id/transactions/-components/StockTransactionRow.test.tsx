import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { StockTransaction } from "api/types.gen";
import { StockTransactionRow } from "./StockTransactionRow";

const update = vi.fn();

vi.mock("routes/shares/-hooks/useUpdateStockTransactionKind", () => ({
    useUpdateStockTransactionKind: () => update,
}));

const transaction = (overrides: Partial<StockTransaction>): StockTransaction => ({
    id: "t1",
    accountId: "i1",
    price: 10,
    quantity: 5,
    description: "Test",
    fees: 0,
    accountHolderName: "Andrew",
    transactionDate: "2026-01-02T00:00:00Z",
    transactionType: "Credit",
    kind: "Trade",
    amount: null,
    ...overrides,
});

const renderRow = (t: StockTransaction) =>
    render(<table><tbody><StockTransactionRow transaction={t} /></tbody></table>);

describe("StockTransactionRow", () => {
    beforeEach(() => update.mockClear());

    it("shows a dividend's amount as a positive total with dashes for quantity and price", () => {
        const { container } = renderRow(transaction({ kind: "Dividend", quantity: 0, price: 0, amount: 123.45 }));
        const cells = container.querySelectorAll("td");
        expect(cells[4]).toHaveTextContent("-");
        expect(cells[5]).toHaveTextContent("-");
        expect(cells[7]).toHaveTextContent("123.45");
        expect(cells[7]).not.toHaveTextContent(/-/);
    });

    it("lets a trade purchase be switched to a reinvested dividend", async () => {
        renderRow(transaction({ kind: "Trade" }));
        const select = screen.getByRole("combobox");
        expect(screen.getByRole("option", { name: "Purchase" })).toBeInTheDocument();
        expect(screen.getByRole("option", { name: "Reinvested dividend" })).toBeInTheDocument();
        await userEvent.selectOptions(select, "Reinvested dividend");
        expect(update).toHaveBeenCalledWith("i1", "t1", "DividendReinvestment");
    });

    it("shows a sale as text without a select", () => {
        renderRow(transaction({ transactionType: "Debit", quantity: -5 }));
        expect(screen.getByText("Sale")).toBeInTheDocument();
        expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
    });

    it("shows a reinvested dividend total without a minus sign", () => {
        const { container } = renderRow(transaction({ kind: "DividendReinvestment", quantity: 5, price: 10 }));
        const total = container.querySelectorAll("td")[7];
        expect(total).toHaveTextContent("50.00");
        expect(total).not.toHaveTextContent(/-/);
    });
});
