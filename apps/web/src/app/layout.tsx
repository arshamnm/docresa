import type { Metadata } from "next";
import "./ui.css";

export const metadata: Metadata = {
  title: "داک‌رسا",
  description: "فضای شخصی طراحی و نگهداری سندها",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="fa" dir="rtl">
      <body>
        {children}
        <footer className="site-notices" dir="rtl">
          <a href="/privacy">حریم خصوصی</a>
          <a href="/acceptable-use">استفاده مجاز</a>
        </footer>
      </body>
    </html>
  );
}
