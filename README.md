# Kafa Kafaya / Knockheads

Mobil, takım tabanlı, sunucu otoriteli çok oyunculu oyun. Gereksinim ve tasarım
belgeleri Google Drive'da: `Ekinoks_Game_YGD`, `Ekinoks_Game_YTD`.

## Klasörler

| Klasör | İçerik |
|---|---|
| `unity/` | Unity 6 (6000.6.12f1) projesi: istemci ve headless maç sunucusu. NGO 2.14.0, Unity Transport 6.6.0 |
| `nakama/` | Nakama 3.42.0 + PostgreSQL 16 yerel ortamı ve Go çalışma zamanı modülü |
| `docs/` | Prototip planı ve ölçüm sonuçları |

## Yerel Nakama

```bash
cd nakama
docker compose up --build -d
```

- HTTP API: http://127.0.0.1:7350
- Konsol: http://127.0.0.1:7351 (kullanıcı `admin`, yerel parola `localdev`)
- Sağlık kontrolü:

```bash
curl -s -X POST "http://127.0.0.1:7350/v2/rpc/healthcheck?http_key=defaulthttpkey&unwrap" -d '{}'
```

Go modülü değişince aynı komutla yeniden derlenir. Modül, sunucuyla aynı sürümdeki
`heroiclabs/nakama-pluginbuilder` imajında derlenir; sürüm `NAKAMA_VERSION` ile değiştirilir.

## Unity

Unity Hub'dan `unity/` klasörünü açın. Komut satırından derleme:

```bash
/Applications/Unity/Hub/Editor/6000.6.12f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -quit -projectPath unity -logFile -
```

Maç sunucusu `-server`, gözlemci istemci `-client` argümanıyla başlar (`Assets/Scripts/Net/Bootstrap.cs`).
Prototip sahnesi `PrototypeBuilder` ile kodla üretilir. Ölçüm sonuçları ve çalıştırma adımları: `docs/prototip-tak003.md`.
