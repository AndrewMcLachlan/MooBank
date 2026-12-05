import React, { useEffect, useId, useMemo, useRef, useState } from "react";
import { Icon } from "@andrewmclachlan/moo-ds";
import { useNavigate } from "@tanstack/react-router";
import type { SearchResultGroup } from "api/types.gen";
import { searchGroupMeta, searchPageLink, searchResultLink, type SearchLink } from "./searchResultRoutes";
import { useQuickSearch } from "./useQuickSearch";

interface Row {
    key: string;
    link: SearchLink;
}

const isTypingTarget = (target: EventTarget | null) => {
    const el = target as HTMLElement | null;
    return !!el && (el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.isContentEditable);
};

const pluralise = (count: number) => `${count} account${count === 1 ? "" : "s"}`;

export const HeaderSearch: React.FC = () => {

    const navigate = useNavigate();
    const listId = useId();
    const inputRef = useRef<HTMLInputElement>(null);
    const [term, setTerm] = useState("");
    const [open, setOpen] = useState(false);
    const [active, setActive] = useState(-1);

    const { term: searched, data, isLoading } = useQuickSearch(term);

    const groups: SearchResultGroup[] = useMemo(() => (data?.groups ?? []).filter(g => g.items.length > 0), [data]);
    const transactionTotal = data?.transactions.total ?? 0;

    const rows: Row[] = useMemo(() => {
        const list: Row[] = [];
        groups.forEach(g => {
            g.items.forEach(i => list.push({ key: `${g.type}-${i.id}`, link: searchResultLink(i) }));
            if (g.total > g.items.length) list.push({ key: `${g.type}-more`, link: searchPageLink(searched) });
        });
        if (transactionTotal > 0) list.push({ key: "transactions", link: searchPageLink(searched) });
        return list;
    }, [groups, transactionTotal, searched]);

    useEffect(() => setActive(-1), [data]);

    useEffect(() => {
        const onKeyDown = (e: KeyboardEvent) => {
            const slash = e.key === "/" && !e.ctrlKey && !e.metaKey && !e.altKey;
            const ctrlK = e.key.toLowerCase() === "k" && e.ctrlKey;
            if ((!slash && !ctrlK) || isTypingTarget(e.target)) return;
            e.preventDefault();
            inputRef.current?.focus();
            setOpen(true);
        };
        window.addEventListener("keydown", onKeyDown);
        return () => window.removeEventListener("keydown", onKeyDown);
    }, []);

    const go = (link: SearchLink) => {
        setOpen(false);
        inputRef.current?.blur();
        navigate(link as any);
    };

    const onKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
        switch (e.key) {
            case "ArrowDown":
                e.preventDefault();
                setOpen(true);
                if (rows.length) setActive(a => (a + 1) % rows.length);
                break;
            case "ArrowUp":
                e.preventDefault();
                if (rows.length) setActive(a => (a <= 0 ? rows.length - 1 : a - 1));
                break;
            case "Enter":
                e.preventDefault();
                if (active >= 0 && rows[active]) go(rows[active].link);
                else if (term.trim().length >= 2) go(searchPageLink(term.trim()));
                break;
            case "Escape":
                setOpen(false);
                setActive(-1);
                break;
        }
    };

    const onBlur = (e: React.FocusEvent<HTMLDivElement>) => {
        if (!e.currentTarget.contains(e.relatedTarget as Node)) setOpen(false);
    };

    const expanded = open && term.trim().length >= 2;
    const empty = groups.length === 0 && transactionTotal === 0;
    let rowIndex = -1;

    const rowProps = (index: number, link: SearchLink) => ({
        role: "option" as const,
        id: `${listId}-${index}`,
        "aria-selected": index === active,
        className: index === active ? "search-row active" : "search-row",
        onMouseDown: (e: React.MouseEvent) => e.preventDefault(),
        onClick: () => go(link),
    });

    return (
        <div className="header-search" onBlur={onBlur}>
            <input
                ref={inputRef}
                type="search"
                className="form-control search-box"
                placeholder="Search..."
                role="combobox"
                aria-expanded={expanded}
                aria-controls={listId}
                aria-autocomplete="list"
                aria-label="Search"
                aria-activedescendant={expanded && active >= 0 ? `${listId}-${active}` : undefined}
                value={term}
                onChange={e => { setTerm(e.currentTarget.value); setOpen(true); }}
                onFocus={() => setOpen(true)}
                onKeyDown={onKeyDown}
            />
            {expanded && (
                <div className="search-results">
                    {isLoading && <div className="search-empty">Searching…</div>}
                    {!isLoading && empty && <div className="search-empty">No matches</div>}
                    <div id={listId} role="listbox">
                    {groups.map(g => {
                        const meta = searchGroupMeta[g.type];
                        return (
                            <div key={g.type} role="group" aria-label={meta.label} className="search-group">
                                <div className="search-group-heading" aria-hidden="true"><Icon icon={meta.icon} />{meta.label}</div>
                                {g.items.map(i => {
                                    rowIndex++;
                                    return (
                                        <div key={i.id} {...rowProps(rowIndex, searchResultLink(i))}>
                                            <span className="search-row-name">{i.name}</span>
                                            {i.subtitle && <span className="search-row-subtitle">{i.subtitle}</span>}
                                        </div>
                                    );
                                })}
                                {g.total > g.items.length && (() => {
                                    rowIndex++;
                                    return <div {...rowProps(rowIndex, searchPageLink(searched))} className={rowIndex === active ? "search-row search-more active" : "search-row search-more"}>+{g.total - g.items.length} more</div>;
                                })()}
                            </div>
                        );
                    })}
                    {transactionTotal > 0 && (() => {
                        rowIndex++;
                        return <div {...rowProps(rowIndex, searchPageLink(searched))} className={rowIndex === active ? "search-row search-transactions-row active" : "search-row search-transactions-row"}>
                            {transactionTotal} transaction{transactionTotal === 1 ? "" : "s"} matching '{searched}' in {pluralise(data.transactions.accounts.length)}
                        </div>;
                    })()}
                    </div>
                </div>
            )}
        </div>
    );
};
