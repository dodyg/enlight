# B06 local integration rehearsal

Working tree based on 297ccb8, Windows ARM64, .NET 11, headless Edge, synthetic learner. Run `./tools/Invoke-Checks.ps1 -Task B06`. Passed 1/1. See [shared fixture](../../tests/fixtures/warehouse/Warehouse.cs). Each run generates new IDs. Compare digests within a run.

| Artifact | SHA-256 |
| --- | --- |
| Source, course 96b7705b-38c0-48d0-a5cb-ddd3b733c18b revision 33 | 16a4599618ad19c87674d42b0b3e13a5e0263204dbfcf47c7eeab15b307d555b |
| SCORM 1.2 | 5b709055305288a7313304d631794e8e35b4650cc2b72087e2ec49b0683c9973 |
| SCORM 2004 4th Edition, both builds | 2fc5232a1c0fba1122db9792c2f291541c3acac60f651dca1ef26dedcd587109 |

Both simulator runs restored a partial attempt after exit. Both reported 60 failed then 80 passed as expected. The 2004 record showed completed independently of success and scaled scores 0.6 and 0.8. Both ZIPs included the same learner JSON and all three media digests, without preview files. Rebuilding after disabling 1.2 produced only 2004. Source content stayed unchanged. B05 and U05 remain open. No real LMS or release qualification was run.
