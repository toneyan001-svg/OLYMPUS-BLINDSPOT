"""OLYMPUS.AM offline replay prototype. Run with Python 3.9+."""
import argparse
import json
from datetime import datetime, timezone
from pathlib import Path

DEMO = [
    ("03:41", "PC-03", "failed", "47 failed logins"),
    ("03:45", "PC-03", "remote", "Remote login succeeded"),
    ("03:47", "PC-03", "process", "Unfamiliar program started"),
    ("03:49", "PC-03", "protection", "Antivirus protection disabled"),
    ("03:52", "PC-03", "connection", "Connection to SERVER-01"),
    ("03:55", "SERVER-01", "access", "Financial document accessed"),
    ("04:01", "SERVER-01", "transfer", "Unusual outbound transfer"),
]


def sample():
    return [dict(time="2026-01-01T" + t + ":00+00:00", host=h, kind=k,
                 detail=d, account="demo-user", source="192.0.2.10" if i < 2 else "")
            for i, (t, h, k, d) in enumerate(DEMO)]


def utc(value):
    dt = datetime.fromisoformat(value.replace("Z", "+00:00"))
    if dt.tzinfo is None:
        raise ValueError("Include a UTC offset in every timestamp")
    return dt.astimezone(timezone.utc)


def replay(events, until=None):
    rows = []
    for i, event in enumerate(events, 1):
        if not isinstance(event, dict) or not all(
            isinstance(event.get(key), str) and event[key].strip()
            for key in ("time", "host", "kind", "detail", "account")
        ) or not isinstance(event.get("source", ""), str):
            raise ValueError(f"Invalid record {i}")
        t = utc(event["time"])
        if until is None or t <= until:
            rows.append((t, i, event))
    lines = ["RECORDED EVENTS (UTC)"]
    failed = {}
    leads = []
    for t, i, e in sorted(rows):
        key = e["host"], e["account"], e.get("source", "")
        fields = [json.dumps(v, ensure_ascii=False) for v in (*key, e["detail"])]
        lines.append(f"#{i} {t.isoformat()} | " + " | ".join(fields))
        if not key[2]:
            continue
        if e["kind"] == "failed":
            failed[key] = t, i
        elif e["kind"] == "remote" and key in failed:
            prev, idx = failed[key]
            if 0 < (t - prev).total_seconds() <= 600:
                leads.append(f"#{idx} -> #{i} Possible unauthorized login on {key[0]}. "
                             "Confirm with the account owner and check remote access logs.")
    return "\n".join(lines + ["INVESTIGATION LEADS"] +
                     (leads or ["No matching login sequence. Other risks remain possible."]) +
                     ["UNKNOWN", "Attacker identity, initial compromise and data theft are unproven."])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--input", type=Path, help="UTF-8 JSON array of normalized records")
    parser.add_argument("--until", help="Inclusive ISO timestamp with UTC offset")
    args = parser.parse_args()
    try:
        records = json.loads(args.input.read_text(encoding="utf-8")) if args.input else sample()
        if not isinstance(records, list):
            raise ValueError("Expected an array")
        report = replay(records, utc(args.until) if args.until else None)
    except (ValueError, OSError, OverflowError) as exc:
        parser.error(str(exc))
    print("LOCAL INPUT" if args.input else "SYNTHETIC DEMO")
    print("".join(c if c.isprintable() or c == "\n" else "?" for c in report))
