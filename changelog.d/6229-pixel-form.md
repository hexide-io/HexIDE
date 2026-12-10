### Fixed

- **VB6 controls directly on pixel forms load and save their measured default sizes** (#6229).
  When the form has all four client rectangle lines readable and no outer geometry, controls
  fill in omitted dimensions in twips just as they do on twips forms.
