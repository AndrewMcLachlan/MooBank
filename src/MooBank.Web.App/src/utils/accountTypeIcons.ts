import type { IconType } from "@andrewmclachlan/moo-ds";
import { Bank, Car, Card, CruiseShip, House, MoneyInHand, PieChart, PiggyBank, Stack, Trendline } from "@andrewmclachlan/moo-icons";
import { faLock } from "@fortawesome/free-solid-svg-icons";

export const accountTypeIcons: Record<string, IconType> = {
    Transaction: Bank,
    Savings: PiggyBank,
    Credit: Card,
    Mortgage: House,
    Loan: MoneyInHand,
    Superannuation: CruiseShip,
    Investment: PieChart,
    Shares: Trendline,
    Asset: Car,
    Virtual: Stack,
    "Reserved Sum": faLock,
};
