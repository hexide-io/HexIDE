### Changed

- **AI Chat uses a provider's own key variable only with that provider.** `ANTHROPIC_API_KEY` is for
  `https://api.anthropic.com`, and `OPENAI_API_KEY` for `https://api.openai.com`. For any other service, set
  `HEXIDE_AI_API_KEY`, or `apiKey` in `chat-settings.json`.
