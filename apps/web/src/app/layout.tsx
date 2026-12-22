import type { Metadata } from "next";
import "./ui.css";

export const metadata: Metadata = {
  title: "داک‌رسا",
  description: "فضای شخصی طراحی و نگهداری سندها",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="fa" dir="rtl">
      <body>{children}</body>
    </html>
  );
}
