export function unusedColumnMessage(columnId: string | null | undefined, columns: readonly { id: string; header: string }[]) {
  const column = columns.find(item => item.id === columnId);
  return column ? `ستون «${column.header}» در نگاشت استفاده نشده است.` : "ستونی استفاده‌نشده در مجموعه‌داده وجود دارد.";
}
