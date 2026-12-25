import hashlib
import io
import os
import runpy
import stat
import subprocess  # nosec B404: runs the fixed verifier shipped in this checkout.
import tempfile
import threading
import unittest
import urllib.request
import zipfile
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from secrets import token_hex

SCRIPT = Path(__file__).resolve().parents[2] / ".github/actions/verify-artifact/verify.sh"
ARTIFACT_PATH = "/repos/example/memory/actions/artifacts/123"


class VerifyArtifactTest(unittest.TestCase):
    def run_verification(self, statuses, *, valid_digest=True, staged=b"package"):
        buffer = io.BytesIO()
        with zipfile.ZipFile(buffer, "w") as archive:
            archive.writestr("package.nupkg", b"package")
        zip_data = buffer.getvalue()
        digest = hashlib.sha256(zip_data).hexdigest() if valid_digest else "0" * 64
        downloads = []

        class ArtifactServer(BaseHTTPRequestHandler):
            def do_GET(self):
                if self.path == ARTIFACT_PATH + "/zip":
                    status = statuses[min(len(downloads), len(statuses) - 1)]
                    downloads.append(status)
                    self.send_response(status)
                    self.end_headers()
                    if status == 200:
                        self.wfile.write(zip_data)
                elif self.path == ARTIFACT_PATH:
                    self.send_response(200)
                    self.end_headers()
                else:
                    self.send_error(400)

        with tempfile.TemporaryDirectory() as directory:
            temp = Path(directory)
            source = temp / "staged"
            source.mkdir()
            (source / "package.nupkg").write_bytes(staged)
            # Preserve the retry sequence without waiting for wall-clock backoff.
            sleep = temp / "sleep"
            sleep.write_text("#!/bin/sh\nexit 0\n")
            sleep.chmod(0o755)
            with HTTPServer(("127.0.0.1", 0), ArtifactServer) as server:
                address = f"http://127.0.0.1:{server.server_port}"
                thread = threading.Thread(target=server.serve_forever, kwargs={"poll_interval": 0.01})
                thread.start()
                try:
                    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
                    with opener.open(address + ARTIFACT_PATH) as response:
                        self.assertEqual(response.status, 200)
                    result = subprocess.run(  # nosec B603: fixed command without shell interpolation.
                        ["bash", str(SCRIPT)],
                        env={
                            **os.environ,
                            "PATH": f"{temp}:{os.environ['PATH']}",
                            "GITHUB_API_URL": address,
                            "GITHUB_REPOSITORY": "example/memory",
                            "GH_TOKEN": token_hex(),
                            "ARTIFACT_ID": "123",
                            "ARTIFACT_DIGEST": digest,
                            "SOURCE": str(source),
                            "NO_PROXY": "127.0.0.1",
                            "no_proxy": "127.0.0.1",
                        },
                        capture_output=True,
                        text=True,
                        check=False,
                    )
                finally:
                    server.shutdown()
                    thread.join()
        return result, downloads

    def test_extract_only_validates_the_whole_archive_before_writing(self):
        extract = runpy.run_path(SCRIPT.with_name("extract.py"))["extract_archive"]
        link = zipfile.ZipInfo("link")
        link.external_attr = (stat.S_IFLNK | 0o777) << 16
        with tempfile.TemporaryDirectory() as directory:
            archive = Path(directory) / "artifact.zip"
            destination = Path(directory) / "site"
            for name in ("/absolute", "../parent", "C:/file", "dir\\file", "./index.html", "index.html/child", link):
                with self.subTest(name=name), zipfile.ZipFile(archive, "w") as stream:
                    stream.writestr("index.html", "ok")
                    stream.writestr(name, "invalid")
                with self.assertRaises(ValueError):
                    extract(archive, destination)
                self.assertFalse(destination.exists())
            with zipfile.ZipFile(archive, "w") as stream:
                stream.writestr("csharp/index.html", "ok")
            extract(archive, destination)
            self.assertEqual((destination / "csharp/index.html").read_text(), "ok")
            with self.assertRaises(FileExistsError):
                extract(archive, destination)

    def test_metadata_visible_before_zip(self):
        result, downloads = self.run_verification([404, 200])
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertEqual(downloads, [404, 200])

    def test_persistent_missing_zip_fails_after_bounded_retries(self):
        result, downloads = self.run_verification([404])
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("did not become downloadable after retries", result.stdout)
        self.assertEqual(downloads, [404] * 6)

    def test_forbidden_zip_fails_without_retry(self):
        result, downloads = self.run_verification([403])
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("HTTP 403", result.stdout)
        self.assertEqual(downloads, [403])

    def test_digest_mismatch_fails(self):
        result, downloads = self.run_verification([200], valid_digest=False)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("FAILED", result.stdout)
        self.assertEqual(downloads, [200])

    def test_staged_file_mismatch_fails(self):
        result, downloads = self.run_verification([200], staged=b"other package")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("package.nupkg", result.stdout)
        self.assertEqual(downloads, [200])


if __name__ == "__main__":
    unittest.main()
