### Changed

- **The IDE's own frames are drawn by a bevel of HexIDE's own** (#7491). Nothing moves. The fill of a frame that has one, such as
  the status bar or the monitor in the Form Layout window, now starts on a whole pixel instead of a blended one, so its edge can
  differ by a pixel. `HexIDE.Chrome` holds the control, for a look that will draw its edges.
