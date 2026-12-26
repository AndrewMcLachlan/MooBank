import classNames from "classnames";
import type { ReactNode } from "react";
import { Amount } from "components";
import { formatReturn, isNegativeReturn, noFigure } from "../-utils/performance";

export const Money: React.FC<MoneyProps> = ({ amount, currencyCode, negativeColour }) =>
    amount == null ? <>{noFigure}</> : <Amount amount={Math.round(amount)} currencyCode={currencyCode} decimalPlaces={0} minus negativeColour={negativeColour} />;

export interface MoneyProps {
    amount?: number | null;
    currencyCode: string;
    negativeColour?: boolean;
}

/** A return, with what it's measured over beside it when there is one. */
export const Return: React.FC<ReturnProps> = ({ value, label }) =>
    value == null ? <>{noFigure}</> : <span className={classNames("amount", { negative: isNegativeReturn(value) })}>{formatReturn(value)} {label}</span>;

export interface ReturnProps {
    value?: number | null;
    label: ReactNode;
}
