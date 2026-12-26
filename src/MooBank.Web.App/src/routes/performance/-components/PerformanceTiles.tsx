import type { CSSProperties } from "react";
import { Kpi } from "@andrewmclachlan/moo-ds";
import type { PerformanceBasis, PerformanceSummary } from "api/types.gen";
import { useChartColours } from "utils/chartColours";
import { formatCurrency } from "utils/currency";
import { formatDateLong } from "utils/dateFns";
import { investmentClasses, returnLabel } from "../-utils/performance";
import { Money, Return } from "./Figures";

export const PerformanceTiles: React.FC<PerformanceTilesProps> = ({ classes, total, basis, currencyCode }) => {

    const { investmentClasses: colours } = useChartColours();

    return (
        <div className="performance-tiles">
            {investmentClasses.map(c =>
                <PerformanceTile key={c} name={c} colour={colours[c]} summary={classes.find(s => s.class === c)} basis={basis} currencyCode={currencyCode} />
            )}
            <PerformanceTile name="All investments" colour="var(--secondary-colour)" summary={total} basis={basis} currencyCode={currencyCode} />
        </div>
    );
};

export interface PerformanceTilesProps {
    classes: PerformanceSummary[];
    total: PerformanceSummary;
    basis: PerformanceBasis;
    currencyCode: string;
}

const PerformanceTile: React.FC<PerformanceTileProps> = ({ name, colour, summary, basis, currencyCode }) => {

    const label = returnLabel(summary?.isAnnualised ?? false, basis);

    return (
        <Kpi role="group" aria-label={name} label={name} style={{ "--kpi-bar": colour } as CSSProperties}>
            <Kpi.Value><Return value={summary?.timeWeighted} label={<small>{label}</small>} /></Kpi.Value>
            {summary?.end && <Kpi.Sub>to {formatDateLong(summary.end)}</Kpi.Sub>}
            <dl className="performance-figures">
                <dt>Your return</dt>
                <dd><Return value={summary?.moneyWeighted} label={label} /></dd>
                <dt>Value</dt>
                <dd><Money amount={summary?.end ? summary.value : null} currencyCode={currencyCode} /></dd>
                <dt>Net put in</dt>
                <dd><Money amount={summary?.netPutIn} currencyCode={currencyCode} /></dd>
                <dt>Gain</dt>
                <dd><Money amount={summary?.gain} currencyCode={currencyCode} negativeColour /></dd>
            </dl>
            {summary?.notMeasured > 0 && <Kpi.Sub>Not measured: {formatCurrency(summary.notMeasured, currencyCode, 0)}</Kpi.Sub>}
        </Kpi>
    );
};

interface PerformanceTileProps {
    name: string;
    colour: string;
    summary?: PerformanceSummary;
    basis: PerformanceBasis;
    currencyCode: string;
}
