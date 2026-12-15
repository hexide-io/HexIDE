### Fixed

- **Aligned PictureBoxes follow a running form as it resizes** (#7126). On ordinary forms with the
  measured layout, the top and bottom boxes span the client, the left box fills the space between
  them, and Resize events run in the order measured in oracle PR #7166.
