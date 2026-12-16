### Fixed

- **Aligned PictureBoxes follow VB6's Resize order and positioning rules** (#7168). On supported
  ordinary forms, resizing the form or changing an aligned box's visibility in `Form_Load` raises the boxes' Resize
  events before Show. Direct writes to a box's size or position along its edge raise error 387, and Move sets only
  the thickness. MDI form Show and client resizes raise the boxes' Resize events in top, bottom, left order.
