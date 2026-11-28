# Local LLM and log viewer (optional compose overlays)

Two opt-in overlays next to `deploy/docker-compose.yml`, in the same style as the GlitchTip one
([docker-compose.observability.yml](../deploy/docker-compose.observability.yml)): a separate file each, switched
on with `COMPOSE_FILE` in `deploy/.env`, so the core stack is unchanged for anyone who does not want them.

| Overlay | What it adds | When to use it |
| :--- | :--- | :--- |
| [docker-compose.ollama.yml](../deploy/docker-compose.ollama.yml) | `ollama` (Ollama, CPU only, port not published) and the one-shot `ollama-pull` that downloads the models on first start | No external AI endpoint: summaries, minutes, actions, tags and semantic search run on the box, with no per-use cost |
| [docker-compose.logs.yml](../deploy/docker-compose.logs.yml) | `dozzle` (log viewer on `127.0.0.1:8082`) and `Logs__ViewerUrl` for the API, which shows the **Logs** link in Settings → Maintenance | To watch every service's log live and search it, from the host |

## Switching them on

In `deploy/.env`:

```bash
COMPOSE_PATH_SEPARATOR=,
COMPOSE_FILE=docker-compose.yml,docker-compose.ollama.yml,docker-compose.logs.yml

# Point the API at the local LLM (only with the ollama overlay)
SUMMARY_API_BASE=http://ollama:11434/v1
SUMMARY_MODEL=qwen2.5:7b
EMBED_API_BASE=                    # empty: embeddings use the same endpoint
EMBED_MODEL=nomic-embed-text
LLM_DEFAULT_TIMEOUT_SECONDS=1200   # CPU inference is slow: a long meeting's minutes take minutes
```

Then `docker compose up -d` in `deploy`. Every plain `docker compose` command reads `COMPOSE_FILE` from `.env`,
so no `-f` flags are needed. Note that with `COMPOSE_FILE` set, Compose no longer loads
`docker-compose.override.yml` on its own: list it in `COMPOSE_FILE` too if you keep one.

The first start downloads the models (about 5 GB for `qwen2.5:7b` plus `nomic-embed-text`) into the
`diariz_ollama_data` volume; follow it with `docker compose logs -f ollama-pull`. Later starts only check them.
Other models: `OLLAMA_PULL_MODELS="qwen2.5:7b nomic-embed-text"` (space-separated) in `.env`.

## Design choices

- **Ollama runs on the CPU.** On a single small GPU (6 GB) WhisperX and pyannote need all of it; an LLM on the
  same card would push transcription out of memory. Slower, but nothing competes with the transcription.
  Context window 8192 tokens (Ollama's default, 2048, truncates a meeting transcript); idle models are
  unloaded after 5 minutes.
- **Ollama is not published on the host.** Only the Diariz containers reach it, on the compose network.
- **Dozzle is reachable from the host only.** It reads the Docker socket, and Docker's API through that socket
  amounts to control of the host (the `:ro` mount does not change that). So the port is bound to `127.0.0.1`,
  actions and shell are off, it shows only this project's containers (`DOZZLE_FILTER`), analytics are off,
  and Dozzle Cloud is not used: logs never leave the box. `ComposeOverlayTests` guards these settings.
- **Diariz only links to the viewer.** The API gets no access to Docker; with no `Logs__ViewerUrl` the Logs
  section is hidden. `LOG_VIEWER_URL` in `.env` changes the address the link opens (default
  `http://localhost:8082`).
- Docker keeps the logs (rotated by its log driver): they survive restarts, not a container re-create.

## Switching them off

Remove the overlay from `COMPOSE_FILE` and `docker compose up -d --remove-orphans`. The volumes
(`diariz_ollama_data`, `diariz_dozzle_data`) are kept; delete them with `docker volume rm` if not needed.
