import { notFound } from "next/navigation";
import ApiCheck from "./ApiCheck";

export default function ApiConnectivityPage() {
  if (process.env.NODE_ENV !== "development") notFound();
  return <ApiCheck />;
}
