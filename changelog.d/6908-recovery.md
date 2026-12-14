### Security

- **Recovering unsaved work judges a document's path before following it, when its folder has become a link to
  another computer since the work was backed up** (#6908). Listing the work in Recover Unsaved Work, and restoring a
  document the project no longer holds, each asked about such a path in a way that followed the link to the host, which
  could make Windows offer it the signed-in account's credentials. Such a document is now treated as a missing file:
  its backed-up work is restored as a document of its own.
