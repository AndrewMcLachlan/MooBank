import { BarChart, Hierarchy, PiggyBank, Rules, Stack, Tags, Trendline, TwoCoins } from "@andrewmclachlan/moo-icons";
import type { IconType } from "@andrewmclachlan/moo-ds";
import type { SearchResultItem, SearchResultType } from "api/types.gen";

export interface SearchLink {
    to: string;
    params?: Record<string, string>;
    search?: Record<string, string>;
}

export const searchPagePath = "/search";

export const searchPageLink = (q: string): SearchLink => ({ to: searchPagePath, search: { q } });

export const searchResultLink = (item: SearchResultItem): SearchLink => {
    switch (item.type) {
        case "Account": return { to: "/accounts/$id/transactions", params: { id: item.id } };
        case "VirtualAccount": return { to: "/accounts/$id/virtual/$virtualId/transactions", params: { id: item.parentId, virtualId: item.id } };
        case "Share": return { to: "/shares/$id", params: { id: item.id } };
        case "Asset": return { to: "/assets/$id", params: { id: item.id } };
        case "BillAccount": return { to: "/bills/accounts/$id", params: { id: item.id } };
        case "Tag": return { to: "/tags", search: { search: item.name } };
        case "Group": return { to: "/groups/$id/manage", params: { id: item.id } };
        case "ForecastPlan": return { to: "/planning/forecast", search: { plan: item.id } };
        case "RetirementPlan": return { to: "/planning/retirement", search: { plan: item.id } };
        case "Rule": return { to: "/accounts/$id/rules", params: { id: item.parentId }, search: { search: item.name } };
    }
};

export const searchGroupMeta: Record<SearchResultType, { label: string; icon: IconType }> = {
    Account: { label: "Accounts", icon: PiggyBank },
    VirtualAccount: { label: "Virtual accounts", icon: PiggyBank },
    Share: { label: "Shares", icon: BarChart },
    Asset: { label: "Assets", icon: Hierarchy },
    BillAccount: { label: "Bill accounts", icon: TwoCoins },
    Tag: { label: "Tags", icon: Tags },
    Group: { label: "Groups", icon: Stack },
    ForecastPlan: { label: "Forecast plans", icon: Trendline },
    RetirementPlan: { label: "Retirement plans", icon: Trendline },
    Rule: { label: "Rules", icon: Rules },
};
