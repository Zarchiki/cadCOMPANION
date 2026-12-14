from pathlib import Path
import io
import logging
import cadcompanion_updates as updates


class Response(io.BytesIO):
    def geturl(self):
        return updates.MANIFEST_URL


def manifest(version):
    return f'[project]\nname = "cadcompanion"\nversion = "{version}"\n'.encode()


def test_reports_newer_release_only(monkeypatch):
    monkeypatch.setattr(updates.urllib.request, "urlopen", lambda req, timeout: Response(manifest("1.10.0")))
    check = updates.check_for_update()
    assert check["status"] == "UPDATE_AVAILABLE"
    assert check["auto_update"] is False
    monkeypatch.setattr(updates.urllib.request, "urlopen", lambda req, timeout: Response(manifest("1.2.9")))
    assert updates.check_for_update()["status"] == "UP_TO_DATE"


def test_offline_and_untrusted_metadata(monkeypatch):
    def offline(*args, **kwargs):
        raise OSError("offline")
    monkeypatch.setattr(updates.urllib.request, "urlopen", offline)
    assert updates.check_for_update()["status"] == "UPDATE_CHECK_UNAVAILABLE"
    monkeypatch.setattr(updates.urllib.request, "urlopen", lambda req, timeout: Response(manifest("1.4.0rc1")))
    assert updates.check_for_update()["status"] == "UPDATE_CHECK_UNAVAILABLE"


def test_optional_alert_does_not_write_stdout(monkeypatch, caplog, capsys):
    monkeypatch.delenv("CADCOMPANION_UPDATE_ALERT", raising=False)
    assert updates.start_optional_alert() is None
    monkeypatch.setenv("CADCOMPANION_UPDATE_ALERT", "1")
    monkeypatch.setattr(updates, "check_for_update", lambda: {"status":"UPDATE_AVAILABLE","latest_version":"1.4.0","current_version":updates.CURRENT_VERSION})
    worker=updates.start_optional_alert(logging.getLogger("cad-release-test"))
    worker.join(1)
    assert "1.4.0 is available" in caplog.text
    assert capsys.readouterr().out == ""


def test_current_version_matches_source_package():
    source = Path(__file__).resolve().parents[1] / "pyproject.toml"
    assert updates.CURRENT_VERSION == updates._metadata_version(source.read_text(encoding="utf-8"))
