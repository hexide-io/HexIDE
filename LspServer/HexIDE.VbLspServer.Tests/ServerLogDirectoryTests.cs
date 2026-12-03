// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer.Tests;

public sealed class ServerLogDirectoryTests
{
    [Theory]
    [InlineData("")]
    [InlineData("relative")]
    [InlineData("C:relative")]
    public void Default_log_directory_requires_absolute_local_application_data(string localAppData)
    {
        var resolve = () => global::Program.ResolveLogDirectory(null, "lsp", (_, _) => localAppData);

        resolve.Should().Throw<InvalidOperationException>().WithMessage("*logs folder*");
    }

    [Fact]
    public void Default_log_directory_resolves_before_local_application_data_exists()
    {
        var localAppData = Path.Combine(Path.GetTempPath(), ".local", "share");

        var directory = global::Program.ResolveLogDirectory(null, "lsp", (folder, option) =>
            folder == Environment.SpecialFolder.LocalApplicationData && option == Environment.SpecialFolderOption.DoNotVerify
                ? localAppData : "");

        directory.Should().Be(Path.Combine(localAppData, "HexIDE", "logs", "lsp"));
    }
}
