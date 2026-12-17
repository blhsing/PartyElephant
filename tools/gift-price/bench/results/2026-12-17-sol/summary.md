| Metric | A luna low | B luna medium | C terra low | D sol low |
|---|---|---|---|---|
| Calls scored (attempts) | 10 (10) | 10 (10) | 10 (10) | 10 (17) |
| Failures (timeout, capacity, schema, empty) | 2 | 1 | 0 | 8 |
| Latency median / max (ok calls) | 38.0 s / 75.2 s | 50.7 s / 86.5 s | 18.5 s / 34.0 s | 64.8 s / 79.4 s |
| … exec start median / model turn median | 0.3 s / 32.4 s | 0.2 s / 46.8 s | 0.5 s / 14.7 s | 5.1 s / 59.4 s |
| Total hit (range contains true total) | 5/10 | 5/10 | 6/10 | 2/10 |
| Midpoint log error, median | 0.26 | 0.22 | 0.23 | 0.27 |
| Item hit (matched items) | 6/11 | 5/11 | 6/11 | 2/2 |
| Item ID (true products found) | 11/13 | 11/13 | 11/13 | 2/13 |
| Item count exact, all gifts | 8/10 | 9/10 | 9/10 | 3/10 |
| Item count exact, multi-item gifts (8, 9, 10) | 2/3 | 2/3 | 2/3 | 1/3 |
| Mean abs count error, all / multi | 0.20 / 0.33 | 0.10 / 0.33 | 0.00 / 0.00 | 1.00 / 1.67 |
| Tokens per call: input (cached) / output (reasoning) | 12101 (3996) / 353 (266) | 10686 (2731) / 573 (494) | 11330 (6182) / 264 (189) | 12915 (3456) / 540 (473) |

| Gift | true total | A luna low | B luna medium | C terra low | D sol low |
|---|---|---|---|---|---|
| 1 | 1,699 | 1,200–2,200 ✓, 1 item, 75.2 s | 1,200–2,200 ✓, 1 item, 86.5 s | 1,500–2,800 ✓, 1 item, 14.1 s | 1,500–3,000 ✓, 1 item, 79.4 s |
| 2 | 481 | 300–800 ✓, 1 item, 19.1 s | 299–699 ✓, 1 item, 17.3 s | 250–600 ✓, 1 item, 11.8 s | 350–900 ✓, 1 item, 64.8 s |
| 3 | 698 | 1,000–1,800 ✗, 1 item, 26.6 s | 1,200–1,800 ✗, 1 item, 25.7 s | 800–1,500 ✗, 1 item, 12.8 s | **timeout** (101.8 s) |
| 4 | 1,500 | 700–1,500 ✓, 1 item, 56.4 s | 900–1,500 ✓, 1 item, 53.7 s | 900–1,500 ✓, 1 item, 22.9 s | **timeout** (90.4 s) |
| 5 | 5,865 | 3,990–5,990 ✓, 1 item, 46.7 s | 3,000–5,000 ✗, 1 item, 50.7 s | 3,500–6,000 ✓, 1 item, 16.2 s | **timeout** (90.5 s) |
| 6 | 92 | 300–700 ✗, 1 item, 24.4 s | 300–800 ✗, 1 item, 39.0 s | 500–900 ✗, 1 item, 12.2 s | **timeout** (90.5 s) |
| 7 | 15,580 | **timeout** (90.7 s) | 20,000–29,000 ✗, 1 item, 82.0 s | 5,500–7,000 ✗, 1 item, 23.8 s | **timeout** (90.5 s) |
| 8 | 1,408 | 629–1,649 ✓, 3 items, 36.3 s | 850–2,300 ✓, 3 items, 62.6 s | 850–2,150 ✓, 3 items, 34.0 s | **timeout** (90.5 s) |
| 9 | 1,569 | 700–1,300 ✗, 2 items, 39.8 s | 1,000–1,900 ✓, 2 items, 49.7 s | 1,050–2,150 ✓, 2 items, 30.6 s | **timeout** (90.3 s) |
| 10 | 1,530 | **timeout** (91.2 s) | **timeout** (90.6 s) | 300–900 ✗, 1 item (count ✗), 20.7 s | **empty** (62.8 s) |

Eligibility (≤ 1 failure, median ≤ 20 s, max ≤ 60 s, total hit ≥ 5/10, count exact ≥ 2 of 3 multi): A no, B no, C yes, D no.
Decision (rule §3.4 against the default C, small sample): **C**.
