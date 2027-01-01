# L01–L03 and B01–B04 result

Revision: working tree on top of `604e0b5`, not committed. Environment: Windows 11 ARM64 host, x64 target tools, headless Microsoft Edge for browser checks. Fixtures: `tests/fixtures/player`, the starter course and `sdk/checklist` packed and signed with a key made for each test.

## Expected and observed

| Behaviour | Observed |
| --- | --- |
| Trusted, enabled, pinned module runs in the preview's isolated frame, resumes and completes | Passed (L03) |
| State longer than the module declared is not kept | Passed (L03) |
| Missing module is a note in the preview and blocks publishing at its activity | Passed (L03, B01) |
| Disabled in the course, safe mode, blocked, untrusted: no player code | Passed (B01) |
| Only declared fields leave the course; no editor code or private marker in the snapshot | Passed (B01) |
| SCORM 1.2 and 2004 packages deliver the activity, resume its state and report completion | Passed in the simulators (B03, B04) |
| A 4,096-character state blocks 1.2 and still builds 2004 | Passed (B03) |
| Disable, re-enable and payload preservation | Passed (H04) |

## Defects found and fixed

- C# read `revision` and `sequence` beyond 2^53 − 1, which TypeScript and the contract refuse.
- After a failed preview, the next course received the previous course's attempt state and did not start.

## Counts

L01 4, L02 9, L03 8, B01 6, B02 5, B03 7, B04 5, H01 10, H02 6, H03 7, H04 6, B05 6, U01 4, U02 5, U03 8, C06 6. All passed. `Publish-Native.ps1 -Rid win-x64 -DeploymentOnly` passed both probe modes. The module test host on `sdk/checklist` gave the expected repeated-item warning and exit 0.

The first H04 run failed 4 of 6: its test helper built the sample without the new `player/` folder. The helper was corrected.

## Editor insertion (H04, box open)

The palette inserts an installed activity and the inspector edits its declared fields. Two H04 tests cover insert, edit, undo, unchanged payload bytes, preserved undeclared properties and refused values. H04 8, L03 8, B01 6, U01 4, U02 5, U03 8, C06 6 and both native probe modes passed afterwards. Afterwards a native x64 build of a scratch copy, using its own settings folder, was driven through UI Automation with the sample module: use and trust the module, edit, add and remove items, insert from the palette, undo and redo, and preview.

It found the module frame cutting off its last line, because the sample's margins fell outside the measured height. `component.html` now makes the body contain them; this was confirmed in the running preview, and L02 9, L03 8, B03 7 and B04 5 passed.

Also seen: the Undo, Redo and Open commands icon buttons and the command palette's rows offered UI Automation no Invoke pattern, so the script used the keyboard. Ticking a box in the preview was not tried.

## Not verified

- The native probes use a course without a module activity. The preview was checked only by the run above.
- No real LMS. The module frame has no origin, so an LMS that protects package files with a `SameSite` session cookie may refuse the frame's script requests. Check this first in R02.
- Nothing was operated by hand with a mouse, and no screen reader observed a module activity.
- Schema metadata limits (R02) and schema licensing (R03) are unchanged.
