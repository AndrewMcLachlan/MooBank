import { Kpi, LoadingTableRows, Section, SectionTable, Skeleton } from "@andrewmclachlan/moo-ds";

export const PerformanceSkeleton: React.FC = () => (
    <div className="performance-report" role="status" aria-label="Loading">
        <div className="performance-tiles">
            {[1, 2, 3, 4].map(tile => (
                <Kpi key={tile} label={<Skeleton.Text />}>
                    <Kpi.Value><Skeleton.Text /></Kpi.Value>
                    <Kpi.Sub><Skeleton.Text /></Kpi.Sub>
                    <Skeleton.Text lines={4} />
                </Kpi>
            ))}
        </div>
        <div className="performance-charts">
            <Section>
                <div className="performance-chart-canvas"><Skeleton.Chart variant="line" count={3} /></div>
            </Section>
            <Section>
                <div className="performance-chart-canvas"><Skeleton.Chart variant="bar" count={6} /></div>
            </Section>
        </div>
        <SectionTable header="By instrument" headerSize={3} className="performance-table" responsive>
            <tbody>
                <LoadingTableRows rows={6} cols={9} />
            </tbody>
        </SectionTable>
    </div>
);
