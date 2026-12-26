import { Bar } from "react-chartjs-2";
import { Section } from "@andrewmclachlan/moo-ds";
import type { FinancialYearReturn, PerformanceBasis } from "api/types.gen";
import { useChartColours } from "utils/chartColours";
import { financialYearChartData, financialYearChartOptions } from "../-utils/performance";

export const FinancialYearChart: React.FC<FinancialYearChartProps> = ({ returns, basis }) => {

    const colours = useChartColours();
    const isReal = basis === "Real";

    return (
        <Section header={isReal ? "Real return by financial year" : "Return by financial year"} headerSize={3}>
            {returns.length === 0
                ? <p className="performance-note">No full financial years yet.</p>
                : <div className="performance-chart-canvas">
                    <Bar aria-label="Return by financial year for each investment class" data={financialYearChartData(returns, colours.investmentClasses)} options={financialYearChartOptions(colours)} />
                </div>
            }
        </Section>
    );
};

export interface FinancialYearChartProps {
    returns: FinancialYearReturn[];
    basis: PerformanceBasis;
}
