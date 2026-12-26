import { Fragment } from "react";
import { SectionTable } from "@andrewmclachlan/moo-ds";
import type { InstrumentPerformance, InvestmentClass, PerformanceSummary } from "api/types.gen";
import { formatCurrency } from "utils/currency";
import { formatDateLong } from "utils/dateFns";
import { groupByClass, noFigure, reinvestedShare, returnSpan } from "../-utils/performance";
import { Money, Return } from "./Figures";

export const InstrumentTable: React.FC<InstrumentTableProps> = ({ instruments, classes, currencyCode }) => (
    <SectionTable header="By instrument" headerSize={3} className="performance-table" hover responsive>
        <thead>
            <tr>
                <th>Instrument</th>
                <th className="figure">Value</th>
                <th className="figure">Net put in</th>
                <th className="figure">Gain</th>
                <th className="figure">Your return</th>
                <th className="figure">Asset return</th>
                <th className="figure">Income</th>
                <th>To</th>
                <th>Notes</th>
            </tr>
        </thead>
        <tbody>
            {instruments.length === 0 && <tr><td colSpan={9}>Nothing held in this period.</td></tr>}
            {groupByClass(instruments).map(group => (
                <Fragment key={group.class}>
                    <tr className="performance-group">
                        <td>{group.class}</td>
                        <FigureCells figures={classes.find(c => c.class === group.class)} investmentClass={group.class} currencyCode={currencyCode} />
                        <td />
                    </tr>
                    {group.instruments.map(instrument => (
                        <tr key={instrument.id}>
                            <td className="performance-instrument">{instrument.name}</td>
                            {instrument.isMeasured
                                ? <FigureCells figures={instrument} investmentClass={instrument.class} currencyCode={currencyCode} />
                                : <ValueOnlyCells instrument={instrument} />
                            }
                            <td className="performance-notes">{instrument.notes.map(note => <div key={note}>{note}</div>)}</td>
                        </tr>
                    ))}
                </Fragment>
            ))}
        </tbody>
    </SectionTable>
);

export interface InstrumentTableProps {
    instruments: InstrumentPerformance[];
    classes: PerformanceSummary[];
    /** The currency of every amount except those of value-only instruments. */
    currencyCode: string;
}

const incomeText = (figures: InstrumentPerformance | PerformanceSummary, investmentClass: InvestmentClass, currencyCode: string) => {
    if (!figures.start || investmentClass === "Super") return noFigure;
    if (investmentClass === "Cash") return formatCurrency(figures.interest, currencyCode, 0);

    const reinvested = reinvestedShare(figures.dividends, figures.dividendsReinvested);

    return `${formatCurrency(figures.dividends, currencyCode, 0)}${reinvested ? ` (${reinvested} reinvested)` : ""}`;
};

const FigureCells: React.FC<FigureCellsProps> = ({ figures, investmentClass, currencyCode }) => {

    const span = returnSpan(figures?.isAnnualised ?? false);

    return (
        <>
            <td className="figure"><Money amount={figures?.end ? figures.value : null} currencyCode={currencyCode} /></td>
            <td className="figure"><Money amount={figures?.netPutIn} currencyCode={currencyCode} /></td>
            <td className="figure"><Money amount={figures?.gain} currencyCode={currencyCode} negativeColour /></td>
            <td className="figure"><Return value={figures?.moneyWeighted} label={span} /></td>
            <td className="figure"><Return value={figures?.timeWeighted} label={span} /></td>
            <td className="figure">{figures ? incomeText(figures, investmentClass, currencyCode) : noFigure}</td>
            <td className="performance-date">{figures?.end ? formatDateLong(figures.end) : noFigure}</td>
        </>
    );
};

interface FigureCellsProps {
    figures?: InstrumentPerformance | PerformanceSummary;
    investmentClass: InvestmentClass;
    currencyCode: string;
}

const ValueOnlyCells: React.FC<{ instrument: InstrumentPerformance }> = ({ instrument }) => (
    <>
        <td className="figure"><Money amount={instrument.value} currencyCode={instrument.currency} /></td>
        <td className="figure">{noFigure}</td>
        <td className="figure">{noFigure}</td>
        <td className="figure">{noFigure}</td>
        <td className="figure">{noFigure}</td>
        <td className="figure">{noFigure}</td>
        <td className="performance-date">{noFigure}</td>
    </>
);
