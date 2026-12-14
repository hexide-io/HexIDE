### Fixed

- **Financial calculations handle long schedules and more rate edge cases** (#4883). Measured
  long schedules match VB6’s results and error numbers. DDB handles zero and negative bases
  in periods 1 and 2, MIRR raises error 5 for a negative radicand, and IPmt and PPmt handle the measured
  cases at a rate of -1.
