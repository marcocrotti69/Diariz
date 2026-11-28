# Optional compose overlays: local LLM (Ollama) and log viewer (Dozzle)

Date: 2026-11-28 · Fork PR #9 · Release 0.281.0

## Problem
The Filcronet installation ran Ollama and Dozzle from files that existed only on one machine (a local edit of
`deploy/docker-compose.yml`, then a git-ignored `docker-compose.override.yml`). Anyone installing from the fork
got neither: AI steps failed until an external LLM was configured, and the Logs link (0.280.0) never appeared.

## Decision
Two opt-in overlays in the repo, following the GlitchTip precedent (`docker-compose.observability.yml`):
`deploy/docker-compose.ollama.yml` and `deploy/docker-compose.logs.yml`, switched on with `COMPOSE_FILE` in
`deploy/.env`. The base compose file is unchanged, so an installation using an external endpoint is unaffected.

- Ollama: pinned image (`ollama/ollama:0.20.7`), CPU only (the GPU belongs to WhisperX/pyannote), context 8192,
  keep-alive 5 min, healthcheck, not published on the host. A one-shot `ollama-pull` service downloads
  `OLLAMA_PULL_MODELS` (default `qwen2.5:7b nomic-embed-text`) once the server is healthy.
- Dozzle: `127.0.0.1:8082` only, socket read-only, actions/shell/analytics off, filtered to the `diariz` project;
  sets `Logs__ViewerUrl` (`LOG_VIEWER_URL`, default `http://localhost:8082`).
- The API is pointed at Ollama through the existing `SUMMARY_*` / `EMBED_*` variables, documented rather than
  forced by the overlay, so the overlay never silently overrides a configured endpoint.

## Tests
`ComposeOverlayTests`: every overlay keeps `name: diariz` (otherwise volumes get a new prefix and models are
downloaded again, silently); the log viewer is published on loopback only, mounts the socket read-only, and has
actions and shell off.

## Docs
`docs/Local_LLM_and_Log_Viewer.md` (how to switch on/off, design choices), README architecture row,
`deploy/.env.example`, `docs/features.md` (Service logs).
