import { CreatedDocumentPage } from "../../../../workspace-client";
export default async function Page({ params }: { params: Promise<{ documentId: string }> }) { const { documentId } = await params; return <CreatedDocumentPage documentId={documentId} />; }
