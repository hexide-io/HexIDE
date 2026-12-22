### Fixed

- **VB6 UserControls load and save measured sizes when geometry lines are omitted** (#6229).
  The measured controls directly on a twips UserControl get their default dimensions, and a project
  UserControl placed directly on a twips form defaults to 3000 × 1125 twips when both size lines are absent.
