import type { Transaction, TransactionSplit } from "api/types.gen";
import React, { useEffect, useRef, useState } from "react";
import { Col, Form, Row } from "@andrewmclachlan/moo-ds";
import { NewTransactionSplit } from "./NewTransactionSplit";
import { TransactionSplit as TransactionSplitPanel } from "./TransactionSplit";

export const TransactionSplits: React.FC<TransactionSplitsProps> = ({transaction, onChange}) => {

    const nextKey = useRef(0);
    const keyed = (split: TransactionSplit): KeyedSplit => ({ key: nextKey.current++, split });

    const [rows, setRows] = useState<KeyedSplit[]>(() => (transaction.splits ?? []).map(keyed));

    useEffect(() => {
        onChange(rows.map(r => r.split));
    },[rows]);

    const addSplit = (split: TransactionSplit) => {
        setRows([...rows, keyed(split)]);
    }

    const splitChanged = (key: number, split: TransactionSplit) => {
        setRows(rows.map(r => r.key === key ? { key, split } : r));
    };

    const removeSplit = (key: number) => {
        setRows(rows.filter(r => r.key !== key));
    }

    return (
        <>
            <div>
                {rows.map(({ key, split }) =>
                    <TransactionSplitPanel key={key} transaction={transaction} split={split} splitChanged={s => splitChanged(key, s)} removeSplit={() => removeSplit(key)} />
                )}
            </div>
            <div>
                <Row>
                    <Col sm={9}>
                        <Form.Label>Split Transaction</Form.Label>
                    </Col>
                </Row>
                <NewTransactionSplit transaction={transaction} onSave={addSplit} />
            </div>
        </>
    )
}

interface KeyedSplit {
    key: number;
    split: TransactionSplit;
}

export interface TransactionSplitsProps {
    transaction: Transaction;
    onChange: (splits: TransactionSplit[]) => void;
}
