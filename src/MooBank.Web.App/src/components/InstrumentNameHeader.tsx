import React from "react";
import { useFormContext } from "react-hook-form";
import { Icon } from "@andrewmclachlan/moo-ds";
import { accountTypeHues } from "utils/accountTypeHues";
import { accountTypeIcons } from "utils/accountTypeIcons";

export interface InstrumentNameHeaderProps {
    type: string;
}

export const InstrumentNameHeader: React.FC<InstrumentNameHeaderProps> = ({ type }) => {

    const { register } = useFormContext();
    const icon = accountTypeIcons[type];

    return (
        <header className="instrument-name-header">
            {icon &&
                <span
                    className="instrument-type-icon"
                    role="img"
                    aria-label={type}
                    title={type}
                    style={{ "--tile-hue": `var(--hue-${accountTypeHues[type]})` } as React.CSSProperties}
                >
                    <Icon icon={icon} />
                </span>
            }
            <h2>
                <input id="name" type="text" aria-label="Name" required maxLength={50} {...register("name")} />
            </h2>
        </header>
    );
};

InstrumentNameHeader.displayName = "InstrumentNameHeader";
