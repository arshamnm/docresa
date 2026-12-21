import { readFile } from "node:fs/promises";

const workflowPath = new URL("../.github/workflows/verify.yml", import.meta.url);
const source = await readFile(workflowPath, "utf8");
const triggerMatch = source.match(/^on:\s*\r?\n([\s\S]*?)(?=^[A-Za-z_][\w-]*:\s*(?:#.*)?$)/m);
const eventNames = triggerMatch?.[1].match(/^ {2}([A-Za-z_][\w-]*):/gm)?.map(line => line.trim().slice(0, -1)) ?? [];
if (!triggerMatch || eventNames.length !== 1 || eventNames[0] !== "workflow_dispatch") {
  console.error("The verification workflow must use workflow_dispatch as its only trigger.");
  process.exit(1);
}
if (!/^jobs:\s*$/m.test(source)) {
  console.error("The verification workflow has no jobs section.");
  process.exit(1);
}
console.log("Workflow trigger assertion passed: workflow_dispatch only.");
