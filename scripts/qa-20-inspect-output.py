"""Inspect a study ZIP without extracting files."""
import argparse
import json
import sys
import tempfile
import zipfile
from pathlib import Path


def inspect(path, expected_format, expected_names):
    with zipfile.ZipFile(path) as archive:
        entries = archive.namelist()
        if len(entries) != len(set(entries)):
            raise ValueError("Duplicate archive entries")
        manifest = json.loads(archive.read("_docresa_manifest.json"))
        items = manifest["items"]
        successful = [
            item.get("OutputName", item.get("outputName"))
            for item in items
            if item.get("Status", item.get("status")) == "succeeded"
        ]
        if len(successful) != manifest["succeededCount"]:
            raise ValueError("Manifest success count differs from item statuses")
        actual = set(entries) - {"_docresa_manifest.json"}
        if actual != set(successful) or len(actual) != len(successful):
            raise ValueError("Archive entries differ from successful items")
        if expected_names and actual != set(expected_names):
            raise ValueError("Archive entries differ from expected filenames")
        signatures = {"pdf": b"%PDF-", "png": b"\x89PNG\r\n\x1a\n", "jpeg": b"\xff\xd8\xff"}
        extensions = {"pdf": (".pdf",), "png": (".png",), "jpeg": (".jpg", ".jpeg")}
        for name in successful:
            if not name.lower().endswith(extensions[expected_format]):
                raise ValueError(f"Wrong extension: {name}")
            with archive.open(name) as stream:
                if not stream.read(8).startswith(signatures[expected_format]):
                    raise ValueError(f"Wrong file signature: {name}")
        return {"batchId": manifest.get("batchId"), "fileCount": len(successful), "files": successful}


def self_test():
    with tempfile.TemporaryDirectory() as directory:
        path = Path(directory) / "test.zip"
        with zipfile.ZipFile(path, "w") as archive:
            archive.writestr("one.pdf", b"%PDF-1.7")
            archive.writestr("_docresa_manifest.json", json.dumps({
                "succeededCount": 1, "items": [{"OutputName": "one.pdf", "Status": "succeeded"}]
            }))
        assert inspect(path, "pdf", ["one.pdf"])["fileCount"] == 1
        try:
            inspect(path, "png", [])
        except ValueError:
            return
        raise AssertionError("Wrong format was accepted")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("archive", nargs="?")
    parser.add_argument("--format", choices=["pdf", "png", "jpeg"], default="pdf")
    parser.add_argument("--names", nargs="*", default=[])
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    try:
        if args.self_test:
            self_test()
            print("PASS: archive checker self-test")
        elif args.archive:
            print(json.dumps(inspect(args.archive, args.format, args.names), ensure_ascii=False, indent=2))
        else:
            parser.error("archive or --self-test required")
    except (ValueError, KeyError, zipfile.BadZipFile) as error:
        print(error, file=sys.stderr)
        sys.exit(1)
