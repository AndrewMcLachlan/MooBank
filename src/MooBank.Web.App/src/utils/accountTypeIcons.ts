import type { IconType } from "@andrewmclachlan/moo-ds";
import { PieChart, PiggyBank, Stack, Trendline } from "@andrewmclachlan/moo-icons";
import { faBuildingColumns, faCar, faCreditCard, faHandHoldingDollar, faHouse, faLock, faShip } from "@fortawesome/free-solid-svg-icons";

export const accountTypeIcons: Record<string, IconType> = {
    Transaction: faBuildingColumns,
    Savings: PiggyBank,
    Credit: faCreditCard,
    Mortgage: faHouse,
    Loan: faHandHoldingDollar,
    Superannuation: faShip,
    Investment: PieChart,
    Shares: Trendline,
    Asset: faCar,
    Virtual: Stack,
    "Reserved Sum": faLock,
};
