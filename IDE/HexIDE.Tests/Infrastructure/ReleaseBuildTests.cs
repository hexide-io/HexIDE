using System.Text.RegularExpressions;

namespace HexIDE.Tests.Infrastructure;

public partial class ReleaseBuildTests
{
    [Fact]
    public void PublishExcludes32BitLinuxArm()
    {
        PublishJob("build").Should().NotMatchRegex(@"\b(?:name|rid):\s*['""]?linux-arm\b");
    }

    [Fact]
    public void PublishBuildsIntelMacOSOnMacos26()
    {
        PublishJob("build").Should().MatchRegex(
            @"(?m)^\s+- \{ name: macos-amd64,\s+runner: macos-26-intel,\s+rid: osx-x64,\s+os: mac \}$");
    }

    // ── The first-party signing key (#4740) ──────────────────────────────────────────────────────────────────
    // Every restore, build and publish runs the build-time code of the packages it pulls in, so the key is only ever
    // on a runner that does none of them: publish.yml's sign-addins job, behind the addin-signing environment.

    private static string Publish => File.ReadAllText(
        Path.Combine(RepoTree.Root(), ".github", "workflows", "publish.yml")).ReplaceLineEndings("\n");

    // A job runs to the next job, or to the comment introducing it.
    private static string PublishJob(string name) => Regex.Match(
        Publish, $@"(?ms)^  {Regex.Escape(name)}:\n.*?(?=^  [a-z][\w-]*:|^  #|\z)").Value;

    [Fact]
    public void Only_the_signing_job_names_the_first_party_key()
    {
        var workflows = Directory.GetFiles(Path.Combine(RepoTree.Root(), ".github", "workflows"), "*.y*ml");
        var namings = workflows.Sum(file => Regex.Matches(File.ReadAllText(file), @"secrets\.HEXIDE_FIRSTPARTY_KEY\b").Count);

        namings.Should().Be(1, "only publish.yml's sign-addins job may receive the key");
        PublishJob("sign-addins").Should().Contain("${{ secrets.HEXIDE_FIRSTPARTY_KEY }}")
            .And.Contain("\n    environment: addin-signing\n");
    }

    [Fact]
    public void The_signing_job_builds_nothing_and_pins_its_actions()
    {
        var job = PublishJob("sign-addins");

        job.Should().NotBeEmpty();
        job.Should().NotContain("dotnet ", "the packer arrives built and self-contained, so nothing here restores or builds")
            .And.NotContain("setup-dotnet").And.NotContain("msbuild");
        job.Should().Contain("\n    permissions:\n      contents: read\n");
        var uses = Regex.Matches(job, @"(?m)^\s+(?:- )?uses: (\S+)").Select(m => m.Groups[1].Value).ToArray();
        uses.Should().NotBeEmpty().And.OnlyContain(
            action => Regex.IsMatch(action, @"@[0-9a-f]{40}$"), "a moved tag would run new code beside the key");
        job.Should().Contain("artifact-ids: ${{ needs.packer.outputs.artifact-id }}")
            .And.Contain("artifact-ids: ${{ needs.addins.outputs.artifact-id }}");
    }

    [Fact]
    public void Build_legs_take_the_signed_addins_instead_of_packing()
    {
        var build = PublishJob("build");

        build.Should().Contain("needs: [preflight, sign-addins]")
            .And.Contain("artifact-ids: ${{ needs.sign-addins.outputs.artifact-id }}");
        build.Should().NotContain("firstparty").And.NotContain("AddinPacker")
            .And.NotContain("AddinTrustDir", "a build leg holds no key and packs nothing");
        build.IndexOf("Add the signed first-party add-ins to both flavours", StringComparison.Ordinal).Should()
            .BeLessThan(build.IndexOf("- name: Stage both flavours", StringComparison.Ordinal),
                "the macOS seal and the Windows installer must take the add-ins in");
    }

    private static string[] UploadedArtifacts(string job) => Regex.Matches(
            PublishJob(job), @"uses: actions/upload-artifact@[^\n]*\n\s+with:\n\s+name: (\S+)")
        .Select(m => m.Groups[1].Value).ToArray();

    [Fact]
    public void The_release_takes_only_the_artifacts_meant_as_downloads()
    {
        PublishJob("release").Should().Contain("\n          pattern: hexide-*\n",
            "with no pattern, download-artifact fetches every artifact of the run, the packer's included");
        UploadedArtifacts("build").Should().NotBeEmpty()
            .And.OnlyContain(name => name.StartsWith("hexide-", StringComparison.Ordinal));
        foreach (var job in new[] { "packer", "addins", "sign-addins" })
            UploadedArtifacts(job).Should().ContainSingle()
                .Which.Should().NotStartWith("hexide-", $"{job}'s artifact isn't a release asset");
    }

    // The packer builds so the Desktop build can pack with it, but its files stayed in every IDE download until #5571: as
    // an executable, it adds its apphost, deps.json and runtimeconfig to whatever references it. check-release-output.sh
    // refuses them in the Release output; this keeps the reason they're gone in place.
    [Fact]
    public void The_Desktop_build_references_the_packer_without_copying_it()
    {
        var desktop = File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Desktop", "HexIDE.Desktop.csproj"))
            .ReplaceLineEndings("\n");
        var reference = Regex.Match(desktop,
            @"(?s)<ProjectReference Include=""\.\.\\HexIDE\.AddinPacker\\HexIDE\.AddinPacker\.csproj"">.*?</ProjectReference>").Value;

        reference.Should().Contain("<ReferenceOutputAssembly>false</ReferenceOutputAssembly>")
            .And.Contain("<Private>false</Private>");
    }

    // hexide-pack is a release download of its own, for publishers (#5317).
    [Fact]
    public void The_release_waits_for_hexide_pack_and_takes_its_downloads()
    {
        var release = PublishJob("release");
        Regex.Match(release, @"(?m)^    needs: \[([^\]\n]*)\]$").Groups[1].Value
            .Split(',', StringSplitOptions.TrimEntries).Should().Contain("hexide-pack");
        UploadedArtifacts("hexide-pack").Should().ContainSingle()
            .Which.Should().StartWith("hexide-pack-", "the release takes artifacts named hexide-*");
        foreach (var rid in new[] { "win-x64", "linux-x64", "osx-arm64", "osx-x64" })
            PublishJob("hexide-pack").Should().Contain($"rid: {rid} }}");
        release.Should().Contain("`hexide-pack-<platform>.*` is the add-in packer");

        // The archive lands at the artifact's root, the artifacts are merged into one folder, and every file in it is
        // attached: so the download the notes name is there.
        PublishJob("hexide-pack").Should().Contain("\"$RUNNER_TEMP/out/$NAME.zip\"")
            .And.Contain("\"$RUNNER_TEMP/out/$NAME.tar.gz\"")
            .And.Contain("\n          path: ${{ runner.temp }}/out/\n");
        release.Should().Contain("\n          path: artifacts\n          merge-multiple: true\n")
            .And.Contain("\n          fail_on_unmatched_files: true\n          files: artifacts/*\n");
    }

    // The signing step builds its trust folder by copying named files, while the Desktop build packs from the whole
    // firstparty/ folder. So a file pack newly reads from the trust folder reaches every local and CI build, and only the
    // release finds it missing: #5316's hexide-root.pub failed v0.8.0's publish that way (#5893). This lays a throwaway
    // chain out exactly as the step's copy does, and packs with it.
    [GeneratedRegex(@"(?m)^\s*cp ((?:\S+ )+)""\$trust/""\s*$")]
    private static partial Regex TrustCopy();

    // Bash's brace expansion, for the step's own patterns: a{b,c}d is abd acd.
    private static IEnumerable<string> ExpandBraces(string word)
    {
        var open = word.IndexOf('{');
        if (open < 0)
            return [word];
        var close = word.IndexOf('}', open);
        return word[(open + 1)..close].Split(',')
            .SelectMany(choice => ExpandBraces(word[..open] + choice + word[(close + 1)..]));
    }

    private static IReadOnlyList<string> FilesTheSigningStepCopiesIntoItsTrustFolder()
    {
        var copies = TrustCopy().Matches(PublishJob("sign-addins"));
        copies.Should().ContainSingle("the signing step builds its trust folder with one cp into \"$trust/\"");
        return copies[0].Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(ExpandBraces).ToList();
    }

    [Fact]
    public void The_signing_steps_trust_folder_holds_everything_pack_reads()
    {
        var copied = FilesTheSigningStepCopiesIntoItsTrustFolder();
        foreach (var file in copied)
            File.Exists(Path.Combine(RepoTree.Root(), file)).Should().BeTrue($"the signing step copies {file}, which must be in the tree");
        PublishJob("sign-addins").Should().Contain("> \"$trust/firstparty.key\"")
            .And.Contain("--trust \"$trust\"", "pack reads the folder the step built");

        var work = ResolvedTemp.CreateDirectory("hexide-signing-step-");
        try
        {
            var chain = Path.Combine(work, "chain");
            HexIDE.AddinPacker.PackageSigner.GenerateDevTrust(chain);
            var trust = Directory.CreateDirectory(Path.Combine(work, "trust")).FullName;
            foreach (var name in copied.Select(Path.GetFileName))
                File.Copy(Path.Combine(chain, name!), Path.Combine(trust, name!));
            File.Copy(Path.Combine(chain, "firstparty.key"), Path.Combine(trust, "firstparty.key"));
            var src = Directory.CreateDirectory(Path.Combine(work, "src")).FullName;
            File.WriteAllBytes(Path.Combine(src, "test.dll"), [1]);
            var output = Path.Combine(work, "out");

            FluentActions.Invoking(() => HexIDE.AddinPacker.PackageSigner.Pack(new HexIDE.AddinPacker.PackRequest
            {
                SrcDir = src, OutDir = output, Id = "test", Title = "Test", Version = "1.0", Entry = "test.dll", TrustDir = trust,
            })).Should().NotThrow("pack must find everything it reads in the trust folder the signing step builds");
            HexIDE.Addins.PackageVerification.Verify(output, File.ReadAllText(Path.Combine(chain, "hexide-root.pub")))
                .IsVerified.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    [Fact]
    public void Release_and_Desktop_build_read_one_set_of_pack_arguments()
    {
        var arguments = File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.AIChat", "pack.args"))
            .ReplaceLineEndings("\n");
        var desktop = File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE.Desktop", "HexIDE.Desktop.csproj"));

        arguments.Should().StartWith("--id\ncom.hexide.aichat\n");
        arguments.Should().NotContain("--src").And.NotContain("--out").And.NotContain("--trust");
        PublishJob("sign-addins").Should().Contain("done < IDE/HexIDE.AIChat/pack.args")
            .And.Contain("--out \"$RUNNER_TEMP/addins-signed/com.hexide.aichat\"");
        desktop.Should().Contain("<ReadLinesFromFile File=\"$(MSBuildProjectDirectory)/../HexIDE.AIChat/pack.args\">")
            .And.Contain("--out &quot;$(OutDir)addins/com.hexide.aichat&quot;");
    }

    public static bool IsLinux => OperatingSystem.IsLinux();

    [Fact(Skip = "The CI shell guard runs on Linux", SkipUnless = nameof(IsLinux))]
    public void OutputGuardRejectsContaminatedAndMissingOutputs()
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "bash",
            ArgumentList = { Path.Combine(RepoTree.Root(), "scripts", "check-release-output.selftest.sh") },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.Should().Be(0, output + error);
    }

    private static string Job => Regex.Match(
        File.ReadAllText(Path.Combine(RepoTree.Root(), ".github", "workflows", "build.yml"))
            .ReplaceLineEndings("\n"),
        @"(?ms)^  build-ide:\n.*?(?=^  [a-z][\w-]*:|\z)").Value;

    [Fact]
    public void BothShippingProjectsCompileInRelease()
    {
        Job.Should().Contain("dotnet build HexIDE.Desktop -f net11.0 -c Release");
        Job.Should().Contain("dotnet build HexIDE.Standalone -f net11.0 -c Release");
    }

    [Fact]
    public void ReleaseOutputIsCheckedAfterBuilding()
    {
        var build = Job.IndexOf("dotnet build HexIDE.Desktop -f net11.0 -c Release", StringComparison.Ordinal);
        var check = Job.IndexOf("bash ../scripts/check-release-output.sh HexIDE.Desktop/bin/Release/net11.0", StringComparison.Ordinal);
        build.Should().BeGreaterThanOrEqualTo(0);
        check.Should().BeGreaterThan(build);
        Job.Should().NotContain("continue-on-error: true\n        run: bash ../scripts/check-release-output.sh");
    }

    // ── A published release is never replaced (#5424) ────────────────────────────────────────────────────────
    // Dispatching publish.yml again for a published tag would replace its downloads with a build of another commit under
    // the old tag. A draft stays re-runnable: the maintainer checks a draft's assets, and re-runs it, before publishing.

    private const string UnpublishedGuard = "run: bash scripts/check-release-unpublished.sh \"$TAG\"";

    // The guard's steps run unconditionally and take the tag through the environment, never pasted into the script.
    private static void ShouldGuard(string job)
    {
        var step = Regex.Match(job, @"(?ms)^      - name: Refuse [^\n]*\n(?:        [^\n]*\n)+").Value;
        step.Should().Contain(UnpublishedGuard).And.Contain("TAG: ${{ inputs.tag }}").And.Contain("GH_TOKEN: ${{ github.token }}")
            .And.NotContain("if:", "nothing may switch the guard off");
    }

    [Fact]
    public void Every_job_waits_for_the_preflight_that_refuses_a_published_release()
    {
        ShouldGuard(PublishJob("preflight"));

        var jobs = Regex.Matches(Publish[Publish.IndexOf("\njobs:\n", StringComparison.Ordinal)..], @"(?m)^  ([a-z][\w-]*):\n")
            .Select(m => m.Groups[1].Value).ToList();
        var needs = jobs.ToDictionary(job => job, job =>
            Regex.Match(PublishJob(job), @"(?m)^    needs: \[?([^\]\n]*)\]?$").Groups[1].Value
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        bool Reaches(string job) => needs[job].Any(need => need == "preflight" || Reaches(need));

        jobs.Should().Contain(["preflight", "build", "sign-addins", "release"]);
        jobs.Where(job => job != "preflight" && !Reaches(job)).Should().BeEmpty(
            "no job may build, sign or upload before preflight has refused a published release");
    }

    [Fact]
    public void The_release_job_checks_again_just_before_uploading()
    {
        var release = PublishJob("release");
        ShouldGuard(release);

        var steps = Regex.Matches(release, @"(?m)^      - (?:name: |uses: )([^\n]*)$").Select(m => m.Groups[1].Value).ToList();
        steps.FindIndex(step => step.StartsWith("actions/checkout@", StringComparison.Ordinal)).Should()
            .BeLessThan(steps.FindIndex(step => step.StartsWith("actions/download-artifact@", StringComparison.Ordinal)),
                "a checkout empties the workspace, so it must come before the artifacts arrive");
        var upload = steps.FindIndex(step => step.StartsWith("softprops/action-gh-release@", StringComparison.Ordinal));
        steps[upload - 1].Should().Be("Refuse a release published while this run built",
            "the draft may have been published while the run built");
    }

    // These jobs build, sign and upload what people download. A tag moved upstream mustn't change what runs in any of them:
    // packer builds what runs beside the signing key, and addins builds what it signs (#5852's review, #5853).
    [Fact]
    public void Every_publish_action_is_pinned_by_commit()
    {
        var uses = Regex.Matches(Publish, @"(?m)^\s*(?:- )?[""']?uses[""']?\s*:\s*(.+)$").Select(m => m.Groups[1].Value.Trim()).ToArray();

        uses.Should().NotBeEmpty();
        uses.Where(action => !Regex.IsMatch(action, @"^[\w.-]+/[\w./-]+@[0-9a-f]{40} # v\d+\.\d+\.\d+$")).Should().BeEmpty(
            "publish.yml pins every action by commit, with the release it is beside it");
    }

    // A job with no permissions of its own takes the workflow's, so both levels are read. Only creating the release writes.
    [Fact]
    public void Only_the_release_job_can_write()
    {
        var split = Publish.IndexOf("\njobs:\n", StringComparison.Ordinal);
        string[] Granted(string text, string indent)
        {
            var blocks = Regex.Matches(text, $@"(?m)^{indent}permissions:([^\n]*)\n((?:{indent}  [^\n]*\n)*)");
            blocks.Count.Should().BeLessThanOrEqualTo(1);
            return blocks.SelectMany(m => (m.Groups[1].Value + "\n" + m.Groups[2].Value).Split('\n'))
                .Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#')).ToArray();
        }

        Granted(Publish[..split], "").Should().Equal("contents: read");
        var jobs = Regex.Matches(Publish[split..], @"(?m)^  ([a-z][\w-]*):\n").Select(m => m.Groups[1].Value).ToList();
        jobs.Should().Contain(["preflight", "packer", "addins", "sign-addins", "build", "release"]);
        foreach (var job in jobs)
        {
            var granted = Granted(PublishJob(job), "    ");
            if (job == "release")
                granted.Should().Equal("contents: write");
            else if (granted.Length > 0)
                granted.Should().Equal(["contents: read"], $"{job} only reads the repository");
        }
    }

    [Fact(Skip = "The CI shell guard runs on Linux", SkipUnless = nameof(IsLinux))]
    public void UnpublishedGuardRefusesAPublishedReleaseAndAllowsADraft()
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "bash",
            ArgumentList = { Path.Combine(RepoTree.Root(), "scripts", "check-release-unpublished.selftest.sh") },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.Should().Be(0, output + error);
    }

    // ── hexide.io's revocation list (#4537, #315) ─────────────────────────────────────────────────────────────────
    // The job's own script, run with stand-ins for the fetch and the packer. An older list than the one a release ships
    // would leave every copy of it reporting that its checks fail.

    [Theory(Skip = "The CI shell guard runs on Linux", SkipUnless = nameof(IsLinux))]
    [InlineData("2099-01-01T00:00:00Z", 0, 0)]
    [InlineData("the shipped time", 0, 0)]
    [InlineData("2020-01-01T00:00:00Z", 0, 1)]
    [InlineData("soon", 0, 1)]
    [InlineData("2099-01-01T00:00:00Z", 2, 1)]
    public async Task The_release_refuses_a_published_list_that_fails_or_is_older_than_the_one_it_ships(string issued, int packerExit, int expected)
    {
        var shipped = Regex.Match(File.ReadAllText(Path.Combine(RepoTree.Root(), "IDE", "HexIDE", "Addins", "Trust", "revocations.json")),
            "\"issuedUtc\": \"([^\"]+)\"").Groups[1].Value;
        shipped.Should().NotBeEmpty();
        var step = Regex.Match(PublishJob("revocations"), @"(?ms)^        run: \|\n(.*)\z").Groups[1].Value;
        var directory = Directory.CreateTempSubdirectory("hexide-release-list-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(directory, "served.json"),
                $$"""{ "issuedUtc": "{{(issued == "the shipped time" ? shipped : issued)}}" }""");
            File.WriteAllText(Path.Combine(directory, "step.sh"), $$"""
                curl() { while [ "$1" != -o ]; do shift; done; cp '{{directory}}/served.json' "$2"; }
                dotnet() { return {{packerExit}}; }

                """.ReplaceLineEndings("\n") + Regex.Replace(step, "(?m)^          ", ""));
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "bash", ArgumentList = { Path.Combine(directory, "step.sh") }, WorkingDirectory = RepoTree.Root(),
                Environment = { ["REVOCATIONS_MUST_VERIFY"] = "1" }, RedirectStandardOutput = true, RedirectStandardError = true,
            })!;
            var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);

            process.ExitCode.Should().Be(expected, await output + await error);
        }
        finally { Directory.Delete(directory, true); }
    }

    // ── The tag is checked before anything reads it (#5924) ───────────────────────────────────────────────────────
    // The tag names the release, its links and the macOS bundle's version. Its shape is checked first, in the preflight
    // every other job waits for, and WorkflowInputTests keeps every script taking it through env:.

    [Fact]
    public void The_preflight_checks_the_tags_shape_before_any_step_reads_it()
    {
        var job = Regex.Replace(PublishJob("preflight"), @"(?m)^ *#.*\n", "");
        var steps = Regex.Matches(job, @"(?ms)^      - .*?(?=^      - |\z)").Select(m => m.Value).ToList();
        var first = steps.FindIndex(step => step.Contains("inputs.tag", StringComparison.Ordinal));

        first.Should().BeGreaterThan(0);
        steps.Take(first).Should().OnlyContain(step => step.StartsWith("      - uses: actions/checkout@", StringComparison.Ordinal),
            "only the checkout comes before the check");
        steps[first].Should().Contain("run: bash scripts/check-release-tag.sh \"$TAG\"").And.Contain("TAG: ${{ inputs.tag }}")
            .And.NotContain("if:", "nothing may switch the check off");
    }

    [Fact(Skip = "The CI shell guard runs on Linux", SkipUnless = nameof(IsLinux))]
    public void TagCheckRefusesAnythingButAReleaseVersion()
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "bash",
            ArgumentList = { Path.Combine(RepoTree.Root(), "scripts", "check-release-tag.selftest.sh") },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.Should().Be(0, output + error);
    }
}
