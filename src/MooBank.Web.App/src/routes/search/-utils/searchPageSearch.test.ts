import { describe, expect, it } from "vitest";
import { validateSearchPageSearch } from "./searchPageSearch";

describe("validateSearchPageSearch", () => {

    /** Given a query string, When validated, Then q is kept trimmed. */
    it("parses q", () => {
        expect(validateSearchPageSearch({ q: "  plumber " })).toEqual({ q: "plumber" });
    });

    /** Given no or a non-string q, When validated, Then q is empty. */
    it("defaults q to empty", () => {
        expect(validateSearchPageSearch({})).toEqual({ q: "" });
        expect(validateSearchPageSearch({ q: 42 })).toEqual({ q: "" });
    });

    /** Given a single account id string, When validated, Then accounts is a one-item array. */
    it("parses a single account string", () => {
        expect(validateSearchPageSearch({ q: "pl", accounts: "acc-1" }).accounts).toEqual(["acc-1"]);
    });

    /** Given an array of account ids with junk entries, When validated, Then only non-empty strings are kept. */
    it("parses an account array and drops junk", () => {
        expect(validateSearchPageSearch({ q: "pl", accounts: ["acc-1", "", 3, null, "acc-2"] }).accounts).toEqual(["acc-1", "acc-2"]);
    });

    /** Given an empty accounts value, When validated, Then accounts is omitted. */
    it("omits empty accounts", () => {
        expect(validateSearchPageSearch({ q: "pl", accounts: [] })).toEqual({ q: "pl" });
        expect(validateSearchPageSearch({ q: "pl", accounts: "" })).toEqual({ q: "pl" });
    });

    /** Given a numeric page (number or string), When validated, Then page is a number; page 1 and junk are dropped. */
    it("parses a numeric page", () => {
        expect(validateSearchPageSearch({ q: "pl", page: "3" }).page).toBe(3);
        expect(validateSearchPageSearch({ q: "pl", page: 2 }).page).toBe(2);
        expect(validateSearchPageSearch({ q: "pl", page: 1 }).page).toBeUndefined();
        expect(validateSearchPageSearch({ q: "pl", page: "abc" }).page).toBeUndefined();
        expect(validateSearchPageSearch({ q: "pl", page: -4 }).page).toBeUndefined();
    });

    /** Given sort params, When validated, Then non-default values are kept and junk dropped. */
    it("parses sort and drops junk", () => {
        expect(validateSearchPageSearch({ q: "pl", sortField: "AccountName", sortDirection: "Ascending" })).toEqual({ q: "pl", sortField: "AccountName", sortDirection: "Ascending" });
        expect(validateSearchPageSearch({ q: "pl", sortField: "TransactionTime", sortDirection: "Descending" })).toEqual({ q: "pl" });
        expect(validateSearchPageSearch({ q: "pl", sortField: 7, sortDirection: "Sideways" })).toEqual({ q: "pl" });
    });

    /** Given unknown params, When validated, Then they are dropped. */
    it("drops unknown params", () => {
        expect(validateSearchPageSearch({ q: "pl", foo: "bar" })).toEqual({ q: "pl" });
    });
});
