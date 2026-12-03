// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors
// Compiled into HexIDE.Core and, by link, into the language server, beside ConditionalCompilation.cs, which returns it. Its
// own file so the add-in API's guard covers it without covering that file's other types (#6179).

namespace HexIDE.Language;

/// <summary>Lines <see cref="First"/> to <see cref="Last"/>, 1-based and inclusive.</summary>
public readonly record struct LineRange(int First, int Last)
{
    public bool Contains(int line) => line >= First && line <= Last;
}
