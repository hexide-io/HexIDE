### Added

- **Running MDI forms can show a menu bar and aligned PictureBoxes** (part of #5313). The bar uses the program's menu colour. One PictureBox can fill each of the top, bottom and left edges, and the workspace scrolls when child windows extend past it. Widening the parent raises its Resize once, before the PictureBox Resize events, and the deferred scroll bar update raises no Resize. Timer, CommonDialog and ImageList can load on the MDI form. Other controls and alignments, unmeasured Resize orders and MDI child menus still report their gaps.
