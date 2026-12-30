# Warehouse induction rehearsal

[Warehouse.cs](Warehouse.cs) creates a temporary blank course, disables both publishers and drives the desktop editing model. It saves, compares serialized content across reopen, edits a title and saves again. Each run creates new IDs. The same saved course supplies both targets within B06.

The original synthetic media show a teal rectangle approaching a yellow crossing line and stopping short of it. The PNG is a still of the three-second silent H.264 clip. The WebVTT track and transcript describe the demonstration. No external media or network is required at playback. A hands-on rehearsal with a safety photograph remains open.

Run the two checks separately from the repository root.

- `./tools/Invoke-Checks.ps1 -Task U05` checks authoring with publishers off and learner events in Edge.
- `./tools/Invoke-Checks.ps1 -Task B06` enables both publishers after authoring, inspects the actual ZIPs, exercises both simulators and repeats 2004 with 1.2 off. Source and package digests are printed in the TRX output.

Expected sequence in both scenarios

1. Acknowledge the crossing instruction. Answer the first two questions and restore the partial attempt.
2. Submit three of five correct. Expect completion, 60 percent and failed.
3. Retry with four of five correct. Expect 80 percent and passed, with two submissions used. SCORM 2004 also reports 0.6 and 0.8 as scaled scores.
