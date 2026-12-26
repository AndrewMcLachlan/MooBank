import { Line } from "react-chartjs-2";
import { Section } from "@andrewmclachlan/moo-ds";
import type { GrowthSeries, PerformanceBasis } from "api/types.gen";
import { useChartColours } from "utils/chartColours";
import { growthChartData, growthChartOptions } from "../-utils/performance";

export const GrowthChart: React.FC<GrowthChartProps> = ({ growth, basis, currencyCode }) => {

    const colours = useChartColours();
    const isReal = basis === "Real";

    return (
        <Section header={isReal ? "Growth of $1, in today's dollars" : "Growth of $1"} headerSize={3}>
            {growth.length === 0
                ? <p className="performance-note">Nothing to plot for this period.</p>
                : <div className="performance-chart-canvas">
                    <Line aria-label="Growth of $1 by month for each investment class" data={growthChartData(growth, colours.investmentClasses)} options={growthChartOptions(currencyCode, colours)} />
                </div>
            }
        </Section>
    );
};

export interface GrowthChartProps {
    growth: GrowthSeries[];
    basis: PerformanceBasis;
    currencyCode: string;
}
