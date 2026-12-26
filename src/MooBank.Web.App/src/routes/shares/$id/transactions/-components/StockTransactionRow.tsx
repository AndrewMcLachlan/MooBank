import classNames from "classnames";
import React from "react";

import { Form, formatCurrency } from "@andrewmclachlan/moo-ds";
import type { StockTransaction, StockTransactionKind } from "api/types.gen";
import { useUpdateStockTransactionKind } from "routes/shares/-hooks/useUpdateStockTransactionKind";
import { formatDateShort } from "utils/dateFns";

export const StockTransactionRow: React.FC<StockTransactionRowProps> = (props) => {

    const t = props.transaction;
    const updateKind = useUpdateStockTransactionKind();

    const isDividend = t.kind === "Dividend";
    const isReinvestment = t.kind === "DividendReinvestment";
    const isSale = !isDividend && t.transactionType === "Debit";
    const isPurchase = !isDividend && t.transactionType === "Credit";
    const directional = isPurchase || isSale;

    const absQty = Math.abs(t.quantity);
    const absTotal = isDividend ? Math.abs(t.amount ?? 0) : absQty * t.price + t.fees;

    // A reinvested dividend never took money out of the bank, so it has no minus sign.
    const outflow = isPurchase && !isReinvestment;

    return (
        <tr className="clickable transaction-row">
            <td>{formatDateShort(t.transactionDate)}</td>
            <td className="description" colSpan={props.colspan}>{t.description}</td>
            <td>{t.accountHolderName}</td>
            <td>
                {isDividend && "Cash dividend"}
                {isSale && "Sale"}
                {isPurchase && (
                    <Form.Select
                        value={t.kind}
                        onChange={(e) => updateKind(t.accountId, t.id, e.target.value as StockTransactionKind)}>
                        <option value="Trade">Purchase</option>
                        <option value="DividendReinvestment">Reinvested dividend</option>
                    </Form.Select>
                )}
            </td>
            <td>
                {isDividend ? "-" : (
                    <span className={classNames("amount", isPurchase && "positive", isSale && "negative")}>
                        {directional && (isPurchase ? "+" : "-")}{absQty.toLocaleString()}
                    </span>
                )}
            </td>
            <td>{isDividend ? "-" : <span className="amount">{formatCurrency(t.price)}</span>}</td>
            <td><span className="amount">{formatCurrency(t.fees)}</span></td>
            <td>
                <span className={classNames("amount", (isSale || isDividend) && "positive", outflow && "negative")}>
                    {(isSale || isDividend) && "+"}{outflow && "-"}{formatCurrency(absTotal)}
                </span>
            </td>
        </tr>
    );
}

export interface StockTransactionRowProps {
    transaction: StockTransaction;
    colspan?: number
}
