### Changed

- **Programs start a little sooner and run about a tenth faster** (#6997). Comparing the types of two values went through a library that
  searched every loaded type for how to do it, which took up to 0.8 s of a start.
