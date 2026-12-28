import styles from "./editor.module.css";

export function ColorField({ label, value, onChange, nullable = false }: {
  label: string;
  value: string | null;
  onChange: (color: string | null) => void;
  nullable?: boolean;
}) {
  return <div className={styles.propertyField}>
    <label className={styles.colorField}>{label}
      <span><input type="color" aria-label={label} value={value ?? "#ffffff"} onChange={event => onChange(event.currentTarget.value)} /><bdi>{value?.toUpperCase() ?? "—"}</bdi></span>
    </label>
    {nullable && <label><input type="checkbox" checked={value === null} onChange={event => onChange(event.currentTarget.checked ? null : "#ffffff")} /> بدون رنگ</label>}
  </div>;
}
