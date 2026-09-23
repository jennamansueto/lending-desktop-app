#!/usr/bin/env python3
"""Turns the pipe-delimited output of checksums.sql into baseline.json.

Reads sqlplus stdout on stdin, writes canonical JSON on stdout:
  * fixed key order (insertion order mirrors the emission order of the SQL),
  * two-space indent, LF line endings, trailing newline,
  * no timestamps, hostnames or run metadata, so two runs against identical
    data produce byte-identical files.
Unknown or malformed lines are a hard error: a silently dropped metric would
weaken the baseline.
"""
import json
import sys

ALGORITHM_VERSION = 1
TABLE_ORDER = ["BORROWER", "LOAN_APPLICATION", "LOAN", "PAYMENT_SCHEDULE", "PAYMENT"]


def main() -> int:
    tables: dict[str, dict] = {
        t: {"row_count": None, "column_sums": {}, "row_hash_sum": None, "table_hash": None}
        for t in TABLE_ORDER
    }
    sequences: dict[str, dict] = {}

    for raw in sys.stdin:
        line = raw.strip()
        if not line:
            continue
        parts = line.split("|")
        kind = parts[0]
        if kind == "CHK":
            table, metric = parts[1], parts[2]
            if table not in tables:
                raise SystemExit(f"unexpected table in output: {table}")
            if metric == "ROW_COUNT":
                tables[table]["row_count"] = int(parts[3])
            elif metric == "ROW_HASH_SUM":
                tables[table]["row_hash_sum"] = parts[3]
            elif metric == "TABLE_HASH":
                tables[table]["table_hash"] = parts[3]
            elif metric == "SUM":
                tables[table]["column_sums"][parts[3]] = parts[4]
            else:
                raise SystemExit(f"unexpected metric: {metric}")
        elif kind == "SEQ":
            sequences[parts[1]] = {
                "last_number": int(parts[2]),
                "increment_by": int(parts[3]),
                "min_value": parts[4],
                "max_value": parts[5],
                "cycle": parts[6] == "Y",
                "cache_size": int(parts[7]),
            }
        else:
            raise SystemExit(f"unexpected line in sqlplus output: {line!r}")

    for table, body in tables.items():
        missing = [k for k, v in body.items() if v is None]
        if missing:
            raise SystemExit(f"{table}: missing {missing} in sqlplus output")
        if not body["column_sums"]:
            raise SystemExit(f"{table}: no column sums in sqlplus output")

    doc = {
        "algorithm_version": ALGORITHM_VERSION,
        "source": "oracle",
        "schema": "LENDING",
        "hash": "sha256",
        "tables": tables,
        "sequences": dict(sorted(sequences.items())),
    }
    sys.stdout.write(json.dumps(doc, indent=2, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
