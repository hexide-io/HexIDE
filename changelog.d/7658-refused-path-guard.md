### Security

- **A language server asking about a path that is itself a refused device or file stream no longer has HexIDE read
  it** ([#7658](https://github.com/hexide-io/HexIDE/issues/7658)). The answer expanded the path first, which read
  its attributes wherever the path held a `~`. The path stayed on this computer, so no other computer was contacted.
  A path that names a refused one is now judged by its text alone. One test class now loads refused paths of every kind
  through a project, a group, an add-in's project, crash recovery, code trust and the language-server reach, and
  checks that no read it can see names one.
