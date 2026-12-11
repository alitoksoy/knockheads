// Package main, Kafa Kafaya / Knockheads için Nakama Go çalışma zamanı modülüdür (YTD ADR-004).
package main

import (
	"context"
	"database/sql"
	"encoding/json"

	"github.com/heroiclabs/nakama-common/runtime"
)

const moduleVersion = "0.1.0"

// InitModule, Nakama modülü yüklerken çağırır.
func InitModule(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, initializer runtime.Initializer) error {
	if err := initializer.RegisterRpc("healthcheck", rpcHealthcheck); err != nil {
		return err
	}
	logger.Info("knockheads modülü yüklendi, sürüm %s", moduleVersion)
	return nil
}

// rpcHealthcheck, istemcinin ve maç sunucusunun Nakama'ya ulaşabildiğini doğrular.
func rpcHealthcheck(ctx context.Context, logger runtime.Logger, db *sql.DB, nk runtime.NakamaModule, payload string) (string, error) {
	out, err := json.Marshal(map[string]any{"ok": true, "module": moduleVersion})
	if err != nil {
		return "", runtime.NewError("yanıt oluşturulamadı", 13)
	}
	return string(out), nil
}
