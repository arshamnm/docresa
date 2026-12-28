export function toastDuration(length: number) {
  return Math.min(15000, Math.max(4000, 3000 + length * 50));
}
