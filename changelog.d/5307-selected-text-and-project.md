### Fixed

- **Find Next stops at the end of a Selected Text or multi-document search** (part of #5307).
  Selected Text starts at the selection's start when searching Down and at its end when searching Up.
  Current Project, All Open Documents and All Projects visit the other documents in search order,
  then finish at the original search position. These scopes report completion without a wrap prompt.
