### Fixed

- **Top-aligned AutoSize PictureBoxes keep the form's width** (#922). On ordinary forms their height
  fits the picture at load and when refitted by code, and the aligned layout moves with it.
  Changing BorderStyle on a fitted box redraws its border and refits the picture.
  `Set Picture = Nothing` clears the picture and preserves the box's size.
