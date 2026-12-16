### Added
- **The status bar shows when automation can drive the IDE, and Stop ends it** (#6844). In a launch started with
  `--automation`, or with the setting on, `Automation · <session>` appears while the pipe listens. Hovering says
  whether the automation add-in is serving, and whether `--automation` or the setting turned automation on.
  Right-click it for **Stop Automation**, which closes the pipe and every connection until the IDE next starts.
  When another process already serves the session, it shows `Automation off` and says so.
