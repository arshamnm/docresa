"use client";

import { useEffect, useState } from "react";

type Theme = "system" | "light" | "dark";
const choices: { value: Theme; label: string; path: string }[] = [
  { value: "system", label: "همراه سیستم", path: "M3 4h18v13H3z M8 21h8 M12 17v4" },
  { value: "light", label: "روشن", path: "M12 3v2 M12 19v2 M3 12h2 M19 12h2 M5.6 5.6 7 7 M17 17l1.4 1.4 M18.4 5.6 17 7 M7 17l-1.4 1.4 M16 12a4 4 0 1 1-8 0 4 4 0 0 1 8 0" },
  { value: "dark", label: "تیره", path: "M20.5 14.5A8.5 8.5 0 0 1 9.5 3.5a8.5 8.5 0 1 0 11 11z" },
];

function readTheme(): Theme {
  try {
    const value = localStorage.getItem("docresa-theme");
    return value === "light" || value === "dark" ? value : "system";
  } catch { return "system"; }
}

function applyTheme(theme: Theme, systemDark: boolean) {
  document.documentElement.dataset.theme = theme === "system" ? (systemDark ? "dark" : "light") : theme;
}

export function ThemeToggle() {
  const [theme, setTheme] = useState<Theme>("system");
  useEffect(() => {
    const media = matchMedia("(prefers-color-scheme: dark)");
    const sync = () => { const value = readTheme(); setTheme(value); applyTheme(value, media.matches); };
    sync();
    media.addEventListener("change", sync);
    window.addEventListener("storage", sync);
    return () => { media.removeEventListener("change", sync); window.removeEventListener("storage", sync); };
  }, []);
  function select(value: Theme) {
    try { localStorage.setItem("docresa-theme", value); } catch { /* Storage may be unavailable. */ }
    setTheme(value);
    applyTheme(value, matchMedia("(prefers-color-scheme: dark)").matches);
  }
  return <div className="theme-toggle" role="group" aria-label="ظاهر برنامه">
    {choices.map(choice => <button key={choice.value} type="button" aria-label={choice.label} title={choice.label} aria-pressed={theme === choice.value} onClick={() => select(choice.value)}>
      <svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={choice.path} /></svg>
    </button>)}
  </div>;
}
