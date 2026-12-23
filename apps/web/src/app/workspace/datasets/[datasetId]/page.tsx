import { DatasetEditorPage } from "../../../dataset-client";
export default async function Page({ params }: { params: Promise<{ datasetId: string }> }) {
  const { datasetId } = await params;
  return <DatasetEditorPage datasetId={datasetId} />;
}
