# Test fixtures

- `real/`: real output of usbipd-win 5.3.0 on Windows 11, only with anonymized serial numbers.
- `github/`: answers of the GitHub API about the releases of this repository (`releases/latest`, the same before the first
  release, `releases/tags/nightly`), and the SHA256 file of a release. In `release-latest.json`, `body` and
  `target_commitish` were edited; everything else is unchanged.
- Everything else is **synthetic**: derived from the usbipd-win source code (tag `v5.3.0`, see [SOURCE.md](SOURCE.md)).
  The format of the synthetic state files is checked against the real capture; the error texts are not validated yet.

## Synthetic fixtures

- Serial numbers, instance IDs, GUIDs and IP addresses are obviously fake (`FAKESERIAL0001`,
  `5&FAKE0000&0&2`, `00000000-0000-4000-8000-00000000000n`, …).
- Files are UTF-8 without BOM with CRLF line endings; `.gitattributes` keeps the bytes unchanged.
- `errors/*.txt` hold stderr only. Exit codes and the commands that produce them are listed in
  [SOURCE.md](SOURCE.md#fixtures-in-this-folder).
- Open questions about the real format are collected at the end of [SOURCE.md](SOURCE.md#open-questions).

## Adding real captures

Real output must be captured on a Windows machine (usbipd-win ≥ 5.0) and committed **unchanged**;
do not hand-craft or edit real captures.

```bat
usbipd state > state-raw.json
```

Run this in the **Command Prompt** (cmd), which stores the bytes unchanged. Windows PowerShell re-encodes the output: it
adds a BOM and garbles umlauts (as in `real/state.json`).

Put them into `tests/Fixtures/real/`.

Name files after the scenario they show, e.g. `state-one-attached.json`. When a real capture covers the
same scenario as a synthetic file, replace the synthetic file and note it in `SOURCE.md`.
