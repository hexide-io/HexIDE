### Changed

- **The Object Browser's VBA library comes from the Basic provider** (#6215). The provider asks `vb/builtinSymbols` of
  its own server and lists the answer through `IHexIdeHost.RegisterObjectBrowserLibrary`, and the IDE no longer sends
  the request itself. A server that fails shows the failure under VBA, as text, and one that doesn't answer within
  15 seconds says so, instead of leaving the library loading.
