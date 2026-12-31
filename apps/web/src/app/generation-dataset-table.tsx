"use client";

import { useState } from "react";
import type { DatasetTable } from "../api/datasets";

const pageSize = 20;
const numbers = new Intl.NumberFormat("fa-IR");

export function GenerationDatasetTable({ data, allRows, selectedRows, onToggle, onToggleAll }: {
  data: DatasetTable; allRows: boolean; selectedRows: Set<number>; onToggle: (index: number, checked: boolean) => void; onToggleAll: () => void;
}) {
  const [page, setPage] = useState(0);
  const pages = Math.max(1, Math.ceil(data.rows.length / pageSize));
  const currentPage = Math.min(page, pages - 1);
  const start = currentPage * pageSize;
  const selectedCount = allRows ? data.rows.length : selectedRows.size;
  return <section className="generation-section generation-dataset-table" aria-labelledby="dataset-table-title">
    <div className="dataset-table-heading"><h2 id="dataset-table-title">نمای جدول</h2>
      <button className="button dataset-small-action" type="button" disabled={!data.rows.length} onClick={onToggleAll}>
        {allRows ? "لغو انتخاب همه" : "انتخاب همه"}
      </button>
    </div>
    <p className="muted">{numbers.format(selectedCount)} از {numbers.format(data.rows.length)} ردیف برای تولید انتخاب شده است.</p>
    {data.rows.length ? <>
      <div className="generation-table-scroll" tabIndex={0} role="region" aria-label="جدول انتخاب ردیف‌ها">
        <table><thead><tr><th scope="col">انتخاب</th><th scope="col">ردیف</th>{data.columns.map(column => <th key={column.id} scope="col">{column.header}</th>)}</tr></thead>
          <tbody>{data.rows.slice(start, start + pageSize).map((row, offset) => {
            const index = start + offset;
            return <tr key={index}><td><input type="checkbox" aria-label={`انتخاب ردیف ${numbers.format(index + 1)}`}
              checked={allRows || selectedRows.has(index)} onChange={event => onToggle(index, event.target.checked)} /></td>
              <th scope="row">{numbers.format(index + 1)}</th>{data.columns.map((column, col) => <td key={column.id} title={row[col] ?? ""}>{row[col] ?? ""}</td>)}</tr>;
          })}</tbody></table>
      </div>
      {pages > 1 && <div className="dataset-table-pagination"><button className="button dataset-small-action" type="button" disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)}>قبلی</button>
        <span>{numbers.format(currentPage + 1)} از {numbers.format(pages)}</span>
        <button className="button dataset-small-action" type="button" disabled={currentPage >= pages - 1} onClick={() => setPage(currentPage + 1)}>بعدی</button></div>}
    </> : <p>این مجموعه‌داده ردیفی ندارد. برای افزودن ردیف‌ها آن را ویرایش کنید.</p>}
  </section>;
}
