"use client";

import { useEffect, useState } from "react";
import styles from "./editor.module.css";

export function SliderField({ label, value, min, max, step, onChange }: {
  label: string; value: number; min: number; max: number; step: number; onChange: (value: number) => void;
}) {
  const [draft, setDraft] = useState(String(value));
  useEffect(() => setDraft(String(value)), [value]);
  return <div className={styles.propertyField}>
    <span>{label}</span>
    <div className={styles.sliderField}>
      <input type="range" aria-label={`${label} لغزنده`} min={min} max={max} step={step} value={value} onChange={event => onChange(event.currentTarget.valueAsNumber)} />
      <input type="number" aria-label={label} min={min} max={max} step={step} value={draft}
        onChange={event => {
          const input = event.currentTarget; setDraft(input.value);
          if (Number.isFinite(input.valueAsNumber) && input.valueAsNumber >= min && input.valueAsNumber <= max) onChange(input.valueAsNumber);
        }} onBlur={() => setDraft(String(value))} />
    </div>
  </div>;
}
