import { createFileRoute } from "@tanstack/react-router";
import { Button, Form, SectionForm } from "@andrewmclachlan/moo-ds";
import { CurrencyInput } from "components";
import { type CreateStockTransaction, emptyStockTransaction } from "models/stocks";
import { useForm, useWatch } from "react-hook-form";
import { useNavigate } from "@tanstack/react-router";
import { useCreateStockTransaction } from "routes/shares/-hooks/useCreateStockTransaction";
import { StockHoldingPage } from "../../-components/StockHoldingPage";
import { useStockHolding } from "../../-components/StockHoldingProvider";

export const Route = createFileRoute("/shares/$id/transactions/add")({
    component: AddStockTransaction,
});

function AddStockTransaction() {

    const navigate = useNavigate();

    const stockHolding = useStockHolding();

    const addTransaction = useCreateStockTransaction();

    const form = useForm<CreateStockTransaction>({
        defaultValues: emptyStockTransaction,
    });

    const handleSubmit = (data: CreateStockTransaction) => {
        const { amount, ...rest } = data;
        const transaction: CreateStockTransaction = data.kind === "Dividend"
            ? { ...rest, quantity: 0, price: 0, fees: 0, amount }
            : rest;
        addTransaction(stockHolding.id, transaction);
        navigate({ to: `/shares/${stockHolding.id}/transactions` });
    };

    const kind = useWatch({ control: form.control, name: "kind" });
    const isDividend = kind === "Dividend";

    if (!stockHolding) return null;

    return (
        <StockHoldingPage title="Add Transaction" breadcrumbs={[{ text: "Add", route: `shares/${stockHolding.id}/transactions/add` }]}>
            <SectionForm form={form} onSubmit={handleSubmit}>
                <Form.Group groupId="kind">
                    <Form.Label>Type</Form.Label>
                    <Form.Select>
                        <option value="Trade">Purchase or sale</option>
                        <option value="DividendReinvestment">Reinvested dividend</option>
                        <option value="Dividend">Cash dividend</option>
                    </Form.Select>
                </Form.Group>
                {isDividend && (
                    <Form.Group groupId="amount">
                        <Form.Label>Amount</Form.Label>
                        <CurrencyInput required />
                    </Form.Group>
                )}
                {!isDividend && (
                    <>
                        <Form.Group groupId="quantity">
                            <Form.Label>Quantity</Form.Label>
                            <Form.Input type="number" required maxLength={10} />
                        </Form.Group>
                        <Form.Group groupId="price">
                            <Form.Label>Price</Form.Label>
                            <CurrencyInput required />
                        </Form.Group>
                        <Form.Group groupId="fees">
                            <Form.Label>Fees</Form.Label>
                            <CurrencyInput required />
                        </Form.Group>
                    </>
                )}
                <Form.Group groupId="date">
                    <Form.Label>Date</Form.Label>
                    <Form.Input type="date" required />
                </Form.Group>
                <Form.Group groupId="description">
                    <Form.Label>Description</Form.Label>
                    <Form.TextArea maxLength={255} />
                </Form.Group>
                <Button type="submit" variant="primary">Add</Button>
            </SectionForm>
        </StockHoldingPage>
    );
}
