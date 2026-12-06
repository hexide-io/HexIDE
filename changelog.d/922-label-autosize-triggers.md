### Fixed

- **Runtime Label AutoSize refits after BorderStyle or WordWrap changes** (part of #922). Assigning
  AutoSize True again also refits the caption. With WordWrap off, captions made only of line breaks
  size to one pixel of text width and count CRLF and LFCR as one break each.
