# HexIDE design philosophy

HexIDE is an IDE for many languages, and Visual Basic developers are its first audience. Its VB6 profile
aims to feel **instantly familiar** to anyone who spent years in Visual Basic 6 — the same default
keybindings, the same menus and toolbars, the same muscle memory — while quietly leaving 1998 behind.

## Four principles

**1. Familiar by default.**
If you knew VB6, the VB6 profile means you already know HexIDE. Its default shortcuts, menu structure and
form designer match what your hands expect — you're productive on day one, with nothing to relearn.

**2. Cruft removed or modernised.**
Where VB6 showed its age — dead features, dated dialogs, workarounds for long-gone limitations —
HexIDE drops it or brings it up to date. Never change for its own sake.

**3. Modern touches, folded in gently.**
Conveniences today's developers expect are added *additively and overridably* — they help if you want
them and stay out of the way if you don't. Nothing modern comes at the cost of familiarity.

**4. No language gets special treatment in the IDE itself.**
A language's look is a profile and its behaviour a provider. The IDE gains a seam when VB developers need
one, shaped so another language's provider could use it too, and checked against a provider that exists.

## The test

For any change to the VB6 profile, we ask one question:

> Would a 20-year VB6 professional recognise this instantly — and be glad it's better?

If a change can't pass that test, it doesn't ship in the VB6 profile's default experience. Anything more
adventurous is opt-in, never forced.

A change to the IDE itself answers a second question as well: does it reach every language through the same
seam, VB first but never VB only?
