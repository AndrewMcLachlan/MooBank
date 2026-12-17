import { describe, it, expect, beforeEach, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { LogicalAccount } from "api/types.gen";
import { emptyAccount } from "models/accounts";

const mocks = vi.hoisted(() => ({
    createMutate: vi.fn(),
    updateMutate: vi.fn(),
    navigate: vi.fn(),
}));

vi.mock("../-hooks/useCreateAccount", () => ({
    useCreateAccount: () => ({ mutateAsync: mocks.createMutate, isPending: false }),
}));
vi.mock("../-hooks/useUpdateAccount", () => ({
    useUpdateAccount: () => ({ mutateAsync: mocks.updateMutate, isPending: false }),
}));
vi.mock("hooks/useUser", () => ({
    useUser: () => ({ data: { currency: "AUD" } }),
}));
vi.mock("@tanstack/react-router", () => ({
    useNavigate: () => mocks.navigate,
}));
vi.mock("components", async () => {
    const { useFormContext } = await import("react-hook-form");
    return {
        CurrencySelector: () => null,
        InstitutionSelector: () => {
            const { setValue } = useFormContext();
            return <button type="button" onClick={() => setValue("institutionId", 1)}>Pick institution</button>;
        },
    };
});
vi.mock("components/GroupSelector", () => ({
    GroupSelector: () => null,
}));

import { AccountForm } from "./AccountForm";

const account: LogicalAccount = { ...emptyAccount, id: "acc-1", name: "Home loan", description: "Our mortgage", accountType: "Mortgage" };

beforeEach(() => {
    mocks.createMutate.mockReset().mockResolvedValue(undefined);
    mocks.updateMutate.mockReset().mockResolvedValue(undefined);
    mocks.navigate.mockReset();
});

describe("AccountForm", () => {
    it("submits the supplied account type without showing a type field when creating", async () => {
        const user = userEvent.setup();
        render(<AccountForm accountType="Mortgage" />);

        expect(screen.queryByText("Type")).not.toBeInTheDocument();

        await user.type(document.querySelector("#name")!, "Home loan");
        await user.type(document.querySelector("#description")!, "Our mortgage");
        await user.click(screen.getByRole("button", { name: "Pick institution" }));
        await user.click(screen.getByRole("button", { name: "Save" }));

        await waitFor(() => expect(mocks.createMutate).toHaveBeenCalledTimes(1));
        expect(mocks.createMutate.mock.calls[0][0]).toMatchObject({ name: "Home loan", accountType: "Mortgage", institutionId: 1 });
    });

    it("edits the name in the heading and shows the type as an icon only", async () => {
        const user = userEvent.setup();
        render(<AccountForm account={account} />);

        expect(screen.getByRole("img", { name: "Mortgage" })).toBeInTheDocument();
        expect(screen.queryByText("Type")).not.toBeInTheDocument();

        const name = within(screen.getByRole("heading", { level: 2 })).getByRole("textbox", { name: "Name" });
        expect(name).toHaveValue("Home loan");

        await user.clear(name);
        await user.type(name, "Beach house");
        await user.click(screen.getByRole("button", { name: "Save" }));

        await waitFor(() => expect(mocks.updateMutate).toHaveBeenCalledTimes(1));
        expect(mocks.updateMutate.mock.calls[0][0]).toMatchObject({ id: "acc-1", name: "Beach house", accountType: "Mortgage" });
    });
});
