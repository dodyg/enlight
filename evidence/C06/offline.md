# C06 offline handoff

Use the same extracted development build on two Windows machines with the WebView2 runtime already installed. Use fresh, writable folders. Disconnect both machines before running the checks. Run the commands in PowerShell from the extracted folder. Record the Windows build, processor, WebView2 version, kit SHA-256 and exit codes on each machine.

## Sender

```powershell
.\Enlight.exe probe-deployment .\sender timeout
if ($LASTEXITCODE) { throw "Sender failed" }
Get-Content .\sender\handoff.sha256
```

The probe uses its own settings and an offscreen window. It edits a lesson and quiz, saves with Ctrl+S, exercises worker recovery and publishing, then prepares a course with a picture and theme. Transfer only `sender\handoff.enlight.zip` and `sender\handoff.sha256` to the receiver's extracted folder. Keep the sender's digest for comparison.

## Receiver

```powershell
$expected = (Get-Content -Raw .\handoff.sha256).Trim()
.\Enlight.exe probe-transfer .\handoff.enlight.zip .\received.enlight $expected
if ($LASTEXITCODE) { throw "Receiver failed" }
```

Expect a transfer and read-only reopen success message. The check compares the canonical course, module lock, theme and original media bytes. A digest checks for differences and does not authenticate the sender.

## Window checks

Run `.\Enlight.exe` normally. Use **Open course folder** to open `received.enlight`. Confirm the edited lesson, quiz and picture in preview. Change the question, press Ctrl+S, close and reopen from Recent. Verify **Save as** creates a separate course. Use **Export** and then **Import archive** into an empty location. Record the folder, open-file and save-file picker outcomes. For T01, publish both SCORM editions from the transferred course and inspect each ZIP. Report any unexpected network dependency or missing media.
