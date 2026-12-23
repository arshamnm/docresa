import { WorkspaceFrame } from "../../components";
import { GenerationSetupPage } from "../../generation-client";

export default function Page() {
  return <WorkspaceFrame active="generation"><GenerationSetupPage /></WorkspaceFrame>;
}
