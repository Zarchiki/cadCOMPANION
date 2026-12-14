"""Read-only release metadata check. Never downloads or installs an update."""
import logging
import os
import re
import threading
import urllib.error
import urllib.request

CURRENT_VERSION = "1.3.0"
MANIFEST_URL = "https://raw.githubusercontent.com/Zarchiki/cadCOMPANION/main/pyproject.toml"
PROJECT_URL = "https://github.com/Zarchiki/cadCOMPANION"
MAX_MANIFEST_BYTES = 32768
_STABLE_VERSION = re.compile(r"([0-9]{1,5})\.([0-9]{1,5})\.([0-9]{1,5})")


def _metadata_version(manifest):
    section = ""
    name = None
    version = None
    for line in manifest.splitlines():
        header = re.fullmatch(r"\s*\[([^]\r\n]+)\]\s*(?:#.*)?", line)
        if header:
            section = header.group(1)
            continue
        if section != "project":
            continue
        field = re.fullmatch(r"""\s*(name|version)\s*=\s*["']([^"']+)["']\s*(?:#.*)?""", line)
        if field:
            if field.group(1) == "name":
                if name is not None:
                    raise ValueError("duplicate project name")
                name = field.group(2)
            else:
                if version is not None:
                    raise ValueError("duplicate project version")
                version = field.group(2)
    if name != "cadcompanion" or version is None or not _STABLE_VERSION.fullmatch(version):
        raise ValueError("stable release metadata is unavailable")
    return version


def check_for_update():
    result = {"current_version": CURRENT_VERSION, "repository": PROJECT_URL, "auto_update": False}
    try:
        req = urllib.request.Request(MANIFEST_URL, headers={"Accept": "text/plain", "User-Agent": "cadCOMPANION-update-check"})
        with urllib.request.urlopen(req, timeout=3) as resp:
            if resp.geturl() != MANIFEST_URL:
                raise ValueError("unexpected release metadata location")
            payload = resp.read(MAX_MANIFEST_BYTES + 1)
        if len(payload) > MAX_MANIFEST_BYTES:
            raise ValueError("release metadata exceeds size limit")
        latest = _metadata_version(payload.decode("utf-8"))
        stable = lambda v: tuple(int(x) for x in v.split("."))
        result.update(latest_version=latest, status="UPDATE_AVAILABLE" if stable(latest)>stable(CURRENT_VERSION) else "UP_TO_DATE")
    except (OSError, ValueError, urllib.error.URLError):
        result.update(status="UPDATE_CHECK_UNAVAILABLE")
    return result


def start_optional_alert(logger=None):
    """Opt-in and asynchronous; stderr logger only, never MCP stdout."""
    if os.environ.get("CADCOMPANION_UPDATE_ALERT", "").strip().lower() not in {"1", "true", "yes"}:
        return None
    logger = logger or logging.getLogger(__name__)
    def run():
        result = check_for_update()
        if result["status"] == "UPDATE_AVAILABLE":
            logger.warning("cadCOMPANION %s is available (running %s). Review: %s",
                           result["latest_version"], result["current_version"], PROJECT_URL)
    worker = threading.Thread(target=run, name="cadcompanion-update-alert", daemon=True)
    worker.start()
    return worker
