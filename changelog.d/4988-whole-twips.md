### Fixed

- **Fractional control positions load as whole twips** (part of #4988). Twips containers round through
  Single and pixel or user-scale containers truncate. Saving preserves the original position lines
  until edited, and runtime assignments in twips use Single before rounding.
