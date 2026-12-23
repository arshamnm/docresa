import { WorkspaceFrame } from "../../components";
import { BatchHistoryPage } from "../../batches-client";

export default function Page() {
  return <WorkspaceFrame active="batches"><BatchHistoryPage /></WorkspaceFrame>;
}
