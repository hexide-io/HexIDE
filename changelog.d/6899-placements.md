### Fixed

- **A program can show, hide and focus a UserControl on its form** (part of #6899). Visible accepts Boolean assignments, and
  SetFocus and ZOrder 1 work on a shown placement. Hiding a UserControl placed directly on a form runs Hide inside the
  assignment. Showing it again runs Show at the next event pump. Unloading the form drops any Show still pending from a
  visibility change.
