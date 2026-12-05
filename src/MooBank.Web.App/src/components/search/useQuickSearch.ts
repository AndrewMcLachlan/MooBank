import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { searchOptions } from "api/@tanstack/react-query.gen";

export const quickSearchLimit = 5;
export const quickSearchMinLength = 2;
const debounceMs = 250;

export const useQuickSearch = (term: string) => {
    const trimmed = term.trim();
    const [debounced, setDebounced] = useState(trimmed);

    useEffect(() => {
        const handle = setTimeout(() => setDebounced(trimmed), debounceMs);
        return () => clearTimeout(handle);
    }, [trimmed]);

    const query = useQuery({
        ...searchOptions({ query: { Q: debounced, Limit: quickSearchLimit } }),
        enabled: debounced.length >= quickSearchMinLength,
    });

    const ready = trimmed.length >= quickSearchMinLength;
    const current = ready && debounced === trimmed;

    return { term: debounced, data: current ? query.data : undefined, isLoading: ready && !(current && (query.isSuccess || query.isError)) };
};
