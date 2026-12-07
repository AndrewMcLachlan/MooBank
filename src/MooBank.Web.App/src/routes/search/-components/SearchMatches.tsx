import React from "react";
import { Link } from "@tanstack/react-router";
import { Icon, Section } from "@andrewmclachlan/moo-ds";

import type { SearchResultGroup } from "api/types.gen";
import { searchGroupMeta, searchResultLink } from "components/search/searchResultRoutes";

export const SearchMatches: React.FC<SearchMatchesProps> = ({ groups }) => {

    const nonEmpty = groups.filter(g => g.items.length > 0);

    if (!nonEmpty.length) return null;

    return (
        <div className="search-matches">
            {nonEmpty.map(g => {
                const meta = searchGroupMeta[g.type];
                return (
                    <Section key={g.type} className="search-match-group" header={<span className="search-match-heading"><Icon icon={meta.icon} />{meta.label}</span>} headerSize={4}>
                        <ul>
                            {g.items.map(i =>
                                <li key={i.id}>
                                    <Link {...(searchResultLink(i) as any)}>{i.name}</Link>
                                    {i.subtitle && <span className="search-match-subtitle">{i.subtitle}</span>}
                                </li>
                            )}
                        </ul>
                    </Section>
                );
            })}
        </div>
    );
};

export interface SearchMatchesProps {
    groups: SearchResultGroup[];
}
