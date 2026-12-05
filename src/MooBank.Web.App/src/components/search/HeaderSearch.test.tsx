import { beforeEach, describe, expect, it, vi } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { SearchResults } from "api/types.gen";

const mocks = vi.hoisted(() => ({ search: vi.fn(), navigate: vi.fn() }));

vi.mock("api/sdk.gen", () => ({ search: mocks.search }));
vi.mock("@tanstack/react-router", () => ({ useNavigate: () => mocks.navigate }));

import { HeaderSearch } from "./HeaderSearch";

const results = (overrides: Partial<SearchResults> = {}): SearchResults => ({
    query: "plu",
    groups: [
        { type: "Account", total: 1, items: [{ type: "Account", id: "a1", name: "Plumbing Fund", parentId: null, subtitle: null }] },
        { type: "Tag", total: 1, items: [{ type: "Tag", id: "7", name: "Plumber", parentId: null, subtitle: null }] },
    ],
    transactions: { total: 37, accounts: [{ instrumentId: "a1", name: "A", count: 30 }, { instrumentId: "a2", name: "B", count: 7 }] },
    ...overrides,
});

const renderSearch = () => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return render(<QueryClientProvider client={client}><HeaderSearch /><input aria-label="other" /></QueryClientProvider>);
};

beforeEach(() => {
    vi.clearAllMocks();
    mocks.search.mockResolvedValue({ data: results() });
});

const box = () => screen.getByRole("combobox");

describe("HeaderSearch", () => {
    /** Given one character typed, When the debounce elapses, Then no request is made. */
    it("does not search below two characters", async () => {
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "p");
        await new Promise(r => setTimeout(r, 400));
        expect(mocks.search).not.toHaveBeenCalled();
    });

    /** Given a term, When results arrive, Then groups render with headings in API order. */
    it("renders groups with headings in order", async () => {
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "plu");
        expect(await screen.findByText("Plumbing Fund")).toBeInTheDocument();
        const headings = screen.getAllByRole("group").map(g => g.getAttribute("aria-label"));
        expect(headings).toEqual(["Accounts", "Tags"]);
        expect(mocks.search).toHaveBeenCalledTimes(1);
        expect(mocks.search.mock.lastCall[0].query).toEqual({ Q: "plu", Limit: 5 });
    });

    /** Given transaction matches, Then the summary row shows the total and account count. */
    it("shows the transactions summary row", async () => {
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "plu");
        expect(await screen.findByText("37 transactions matching 'plu' in 2 accounts")).toBeInTheDocument();
    });

    /** Given no transaction matches, Then the summary row is hidden. */
    it("hides the summary row at zero", async () => {
        mocks.search.mockResolvedValue({ data: results({ transactions: { total: 0, accounts: [] } }) });
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "plu");
        await screen.findByText("Plumbing Fund");
        expect(screen.queryByText(/transactions? matching/)).not.toBeInTheDocument();
    });

    /** Given nothing matches, Then "No matches" is shown. */
    it("shows the empty state", async () => {
        mocks.search.mockResolvedValue({ data: results({ groups: [], transactions: { total: 0, accounts: [] } }) });
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "plu");
        expect(await screen.findByText("No matches")).toBeInTheDocument();
    });

    /** Given a group with total 7 and 5 items, Then it shows "+2 more". */
    it("shows +N more when the group is truncated", async () => {
        const items = Array.from({ length: 5 }, (_, i) => ({ type: "Tag" as const, id: `${i}`, name: `Tag ${i}`, parentId: null, subtitle: null }));
        mocks.search.mockResolvedValue({ data: results({ groups: [{ type: "Tag", total: 7, items }] }) });
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "plu");
        expect(await screen.findByText("+2 more")).toBeInTheDocument();
    });

    /** Given results, When ArrowDown then Enter, Then it navigates to the highlighted item. */
    it("navigates to the highlighted item", async () => {
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "plu");
        await screen.findByText("Plumbing Fund");
        await user.keyboard("{ArrowDown}{Enter}");
        expect(mocks.navigate).toHaveBeenCalledWith({ to: "/accounts/$id/transactions", params: { id: "a1" } });
    });

    /** Given nothing highlighted, When Enter, Then it navigates to the full page. */
    it("opens the full page on Enter", async () => {
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "plu");
        await screen.findByText("Plumbing Fund");
        await user.keyboard("{Enter}");
        expect(mocks.navigate).toHaveBeenCalledWith({ to: "/search", search: { q: "plu" } });
    });

    /** Given an open dropdown, When Escape, Then it closes. */
    it("closes on Escape", async () => {
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "plu");
        await screen.findByText("Plumbing Fund");
        expect(box()).toHaveAttribute("aria-expanded", "true");
        await user.keyboard("{Escape}");
        expect(box()).toHaveAttribute("aria-expanded", "false");
        expect(screen.queryByRole("listbox")).not.toBeInTheDocument();
    });

    /** Given focus elsewhere, When "/" is pressed, Then the box is focused; inside another input it is not. */
    it("focuses on / but not while typing elsewhere", async () => {
        const user = userEvent.setup();
        renderSearch();
        await user.keyboard("/");
        expect(box()).toHaveFocus();
        await user.click(screen.getByLabelText("other"));
        await user.keyboard("/");
        expect(screen.getByLabelText("other")).toHaveFocus();
        expect(screen.getByLabelText("other")).toHaveValue("/");
    });

    /** Given "pl" changed to "plu" with "plu" resolving first, When "pl" resolves late, Then only "plu" results show. */
    it("ignores stale results", async () => {
        let resolvePl: (v: unknown) => void;
        let resolvePlu: (v: unknown) => void;
        mocks.search.mockImplementation(({ query }) => new Promise(resolve => { if (query.Q === "pl") resolvePl = resolve; else resolvePlu = resolve; }));
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "pl");
        await waitFor(() => expect(mocks.search).toHaveBeenCalledTimes(1));
        await user.type(box(), "u");
        await waitFor(() => expect(mocks.search).toHaveBeenCalledTimes(2));
        resolvePlu({ data: results() });
        await screen.findByText("Plumbing Fund");
        resolvePl({ data: results({ query: "pl", groups: [{ type: "Tag", total: 1, items: [{ type: "Tag", id: "9", name: "Stale Tag", parentId: null, subtitle: null }] }] }) });
        await new Promise(r => setTimeout(r, 50));
        expect(screen.queryByText("Stale Tag")).not.toBeInTheDocument();
        expect(screen.getByText("Plumbing Fund")).toBeInTheDocument();
    });

    /** Given "pl" results shown, When "plu" is typed, Then the panel stays open showing "Searching…" and not the "pl" results until "plu" resolves. */
    it("stays open with a searching row while the new term is pending", async () => {
        const resolvers: Record<string, (v: unknown) => void> = {};
        mocks.search.mockImplementation(({ query }) => new Promise(resolve => { resolvers[query.Q] = resolve; }));
        const user = userEvent.setup();
        renderSearch();
        await user.type(box(), "pl");
        await waitFor(() => expect(mocks.search).toHaveBeenCalledTimes(1));
        resolvers["pl"]({ data: results({ query: "pl", groups: [{ type: "Tag", total: 1, items: [{ type: "Tag", id: "9", name: "Pl Tag", parentId: null, subtitle: null }] }] }) });
        await screen.findByText("Pl Tag");
        await user.type(box(), "u");
        expect(box()).toHaveAttribute("aria-expanded", "true");
        expect(screen.getByText("Searching…")).toBeInTheDocument();
        expect(screen.queryByText("Pl Tag")).not.toBeInTheDocument();
        await waitFor(() => expect(mocks.search).toHaveBeenCalledTimes(2));
        resolvers["plu"]({ data: results() });
        await screen.findByText("Plumbing Fund");
        expect(screen.queryByText("Searching…")).not.toBeInTheDocument();
    });
});
