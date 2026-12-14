## Why

Starting an external debug session asked whether to run downloaded code only when the launch file itself was marked
as downloaded. A session's program is usually a backend running the loaded project's code, and `docs/debug-launch.md`
says to prepare that workspace and save its sources before launching. So a project whose files came from outside this
computer could have its code run through a local launch file without the question that F5 and an add-in's launch ask
(#6987).

## What Changes

- Modify "Every route that runs the code SHALL ask": an external debug session asks, in one question, about its launch
  file when that is marked, and about every loaded project's code that came from outside this computer and hasn't been
  allowed.
- Add a scenario for a downloaded project started through a local launch file.

## Impact

- Affected spec: `untrusted-code`.
- Affected code: `IProjectRunnerService.MayStartExternalSessionAsync`, which replaces `MayRunFileAsync`, and
  `MainViewViewModel.StartExternalDebugAsync`.
- Affected docs: `docs/untrusted-code.md`.
