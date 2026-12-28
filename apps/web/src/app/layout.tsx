import type { Metadata } from "next";
import "./ui.css";
import { ThemeToggle } from "./theme-toggle";
import { ToastProvider } from "./toasts";

export const metadata: Metadata = {
  title: "داک‌رسا",
  description: "فضای شخصی طراحی و نگهداری سندها",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="fa" dir="rtl" suppressHydrationWarning>
      <head>
        <script dangerouslySetInnerHTML={{ __html: `(function(){try{var p=localStorage.getItem("docresa-theme");document.documentElement.dataset.theme=p==="light"||p==="dark"?p:matchMedia("(prefers-color-scheme: dark)").matches?"dark":"light"}catch(e){}})();` }} />
      </head>
      <body>
        <ToastProvider>{children}</ToastProvider>
        <footer className="site-notices" dir="rtl">
          <a href="/privacy">حریم خصوصی</a>
          <a href="/acceptable-use">استفاده مجاز</a>
          <ThemeToggle />
        </footer>
      </body>
    </html>
  );
}
