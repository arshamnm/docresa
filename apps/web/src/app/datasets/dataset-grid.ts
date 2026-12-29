import type { DatasetTable } from "../../api/datasets";

export const maxDatasetColumns = 100;
export const maxDatasetRows = 500;

export function headerIssues(columns: DatasetTable["columns"]) {
  const groups = new Map<string, number[]>();
  columns.forEach((column, index) => {
    const key = column.header.trim().normalize("NFKC").toLowerCase();
    groups.set(key, [...(groups.get(key) ?? []), index]);
  });
  return [...groups].flatMap(([key, indices]) => !key || indices.length > 1 ? [{ kind: key ? "duplicate" as const : "empty" as const, indices }] : []);
}

export function createColumn(header: string, width: number) {
  const normalized = `ستون ${new Intl.NumberFormat("fa-IR").format(width + 1)}`;
  return { id: crypto.randomUUID(), header: header.trim() || normalized };
}

export function parseClipboardTable(text: string): string[][] {
  const rows: string[][] = [[]];
  let cell = "";
  let quoted = false;
  for (let i = 0; i < text.length; i++) {
    const character = text[i];
    if (character === '"') {
      if (quoted && text[i + 1] === '"') { cell += '"'; i++; }
      else quoted = !quoted;
    } else if (!quoted && (character === "\t" || character === "\n" || character === "\r")) {
      rows[rows.length - 1].push(cell);
      cell = "";
      if (character === "\r" && text[i + 1] === "\n") i++;
      if (character !== "\t") rows.push([]);
    } else cell += character;
  }
  rows[rows.length - 1].push(cell);
  if (rows.length > 1 && rows.at(-1)?.length === 1 && rows.at(-1)?.[0] === "") rows.pop();
  return rows;
}

export function pasteRectangle(table: DatasetTable, startRow: number, startColumn: number, pastedRows: string[][]): DatasetTable | null {
  const columnsNeeded = startColumn + Math.max(0, ...pastedRows.map(row => row.length));
  const rowsNeeded = startRow + pastedRows.length;
  if (columnsNeeded > maxDatasetColumns || rowsNeeded > maxDatasetRows) return null;
  const columns = table.columns.slice();
  while (columns.length < columnsNeeded) columns.push(createColumn("", columns.length));
  const rows = table.rows.map(row => row.slice());
  while (rows.length < rowsNeeded) rows.push(Array(columns.length).fill(""));
  for (const row of rows) while (row.length < columns.length) row.push("");
  for (let rowIndex = 0; rowIndex < pastedRows.length; rowIndex++)
    for (let columnIndex = 0; columnIndex < pastedRows[rowIndex].length; columnIndex++)
      rows[startRow + rowIndex][startColumn + columnIndex] = pastedRows[rowIndex][columnIndex];
  return { ...table, columns, rows };
}
