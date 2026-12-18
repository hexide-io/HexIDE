### Fixed

- **Escape returns keyboard focus after closing a running form's menu** (#7387). Typing resumes in
  the previously focused control, and the form's `ActiveControl` no longer reports a menu item.
