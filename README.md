# Fellowship Data Extractor

Exports the game data of Fellowship (Chief Rebel AB) and serves it as a website, HTTP API, MCP
server and [NuGet package](src/Fellowship.SDK/README.md). Unofficial fan project; see
[Licence](#licence).

## Requirements

- .NET 10 SDK
- Fellowship installed through Steam. It's found in your Steam libraries automatically. Otherwise
  set `FELLOWSHIP_INSTALL` to the install folder.
- Docker, only to run the codex locally

## Export the game data

```shell
dotnet run --project src/FellowshipExtractor
```

This writes `output/export-<steam build id>/` and `output/ui/`. For options, see
[src/FellowshipExtractor](src/FellowshipExtractor/README.md).

## Run the codex

```shell
dotnet run --project src/FellowshipExtractor.Publisher
dotnet run --project src/FellowshipExtractor.AppHost
```

## Show tooltips on your own site

```html
<script src="https://cdn.codex.fellowshipanalyzer.com/js/tooltips.js" async></script>
```

The script is `cdn/js/tooltips.js`, and a deploy publishes it to the bucket. Each link to a codex page, except a hero's, then has its tooltip on hover and on tap. With
`data-mobile="false"` on the script element, a tap follows the link. See
[codex.fellowshipanalyzer.com/embed](https://codex.fellowshipanalyzer.com/embed).

## Use the MCP server

```shell
dotnet build src/Fellowship.Codex.Mcp -c Release
```

`.mcp.json` then serves the newest export in `output/` to Claude Code.

## Deploy

A push to `master` runs `.github/workflows/deploy.yml`. It deploys the codex, publishes the export, the
textures and `cdn/js/tooltips.js` to the bucket, and applies `deploy/aws/fellowship-codex.yaml` to the
`fellowship-codex` CloudFormation stack.

The `deploy` job deploys the container through [TrustedDeploy](https://github.com/Seriousnes/TrustedDeploy), which
accepts the workflow's GitHub OIDC token. `deploy/deploy-container.sh` sends the request with the image tag and the
secret settings.

To prepare the server and the repository:

1. Copy `deploy/server/setup.sh` and `deploy/caddy/codex.caddy` to one folder on the server, and run `setup.sh` there.
   It installs Docker and the Caddy site, and restarts Docker.
2. Install TrustedDeploy with `--image-prefix ghcr.io/seriousnes/`.
3. In its web UI, add this app:

   | Field | Value |
   |---|---|
   | Name | `fellowship-codex` |
   | Image | `ghcr.io/seriousnes/fellowship-codex` |
   | Host port | 5280 |
   | Container port | 8080 |
   | Health path | `/health` |
   | Memory | 512 |
   | Volumes | `codex_codex-data:/data` |
   | Settings | `DOTNET_gcServer=0`, `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, `ASPNETCORE_URLS=http://+:8080`, `Usage__Database=/data/usage.db` |

4. Add a trusted publisher to the app: this repository, `deploy.yml` and `refs/heads/master`.
5. Save TrustedDeploy's URL as the repository variable `DEPLOY_URL`.

Two templates are applied by hand in the CloudFormation console:

- `deploy/aws/fellowship-codex-github.yaml`, in the region of the `fellowship-codex` stack. It creates the
  role the workflow assumes. Save its `RoleArn` output as the repository secret `INFRASTRUCTURE_ROLE_ARN`.
- `deploy/aws/fellowship-codex-certificate.yaml`, in `us-east-1`. It creates the CDN's certificate, which
  ACM renews.

The workflow's role cannot change IAM, so a change to the users in `fellowship-codex.yaml` is applied by hand
too.

## Without the game

The checkout already has the latest export in `output/`. You can also download it from
`https://codex.fellowshipanalyzer.com/api/export/entities.jsonl` and `.../settings.json`.

## Licence

The source code is under the [MIT licence](LICENSE). Fellowship game content belongs to Chief Rebel
AB and is not covered by that licence. This includes names, artwork, textures, text and game data,
and the extracted files in `output/` and `mappings/`. For details, see [NOTICE.md](NOTICE.md).
