### Fixed

- **Qualified VB6 calls inside `With` keep indexed expressions intact as arguments** (#5866).
  The interpreter and bundled language server handle a further index or method call, addition and
  equality comparisons, and dotted receivers such as `y.Child` in `y.Child.M .Objs(0).Value`.
