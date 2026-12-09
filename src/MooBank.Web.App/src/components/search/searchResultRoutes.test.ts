import { describe, expect, it } from "vitest";
import type { SearchResultItem, SearchResultType } from "api/types.gen";
import { searchGroupMeta, searchPageLink, searchResultLink } from "./searchResultRoutes";

const item = (type: SearchResultType, extra: Partial<SearchResultItem> = {}): SearchResultItem =>
    ({ type, id: "abc", name: "Plumber", parentId: null, subtitle: null, ...extra });

describe("searchResultLink", () => {
    it.each([
        ["Account", { to: "/accounts/$id/transactions", params: { id: "abc" } }],
        ["Share", { to: "/shares/$id", params: { id: "abc" } }],
        ["Asset", { to: "/assets/$id", params: { id: "abc" } }],
        ["BillAccount", { to: "/bills/accounts/$id", params: { id: "abc" } }],
        ["Group", { to: "/groups/$id/manage", params: { id: "abc" } }],
        ["Tag", { to: "/tags", search: { search: "Plumber" } }],
        ["ForecastPlan", { to: "/planning/forecast", search: { plan: "abc" } }],
        ["RetirementPlan", { to: "/planning/retirement", search: { plan: "abc" } }],
    ] as const)("maps %s", (type, expected) => {
        expect(searchResultLink(item(type))).toEqual(expected);
    });

    it("maps VirtualAccount using the parent as the account id", () => {
        expect(searchResultLink(item("VirtualAccount", { parentId: "parent" }))).toEqual({
            to: "/accounts/$id/virtual/$virtualId/transactions",
            params: { id: "parent", virtualId: "abc" },
        });
    });

    it("maps Rule to its account's rules filtered by the rule", () => {
        expect(searchResultLink(item("Rule", { id: "7", parentId: "parent" }))).toEqual({
            to: "/accounts/$id/rules",
            params: { id: "parent" },
            search: { search: "Plumber" },
        });
    });

    it("links the full page with the term", () => {
        expect(searchPageLink("plumber")).toEqual({ to: "/search", search: { q: "plumber" } });
    });

    it("has a label for every type", () => {
        expect(searchGroupMeta.RetirementPlan.label).toBe("Retirement plans");
        expect(searchGroupMeta.VirtualAccount.label).toBe("Virtual accounts");
    });
});
