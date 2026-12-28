package manager

import (
	"context"
	"time"
)

// Traffic is what crossed a sharing phone's USB network adapter since sharing
// was first seen. Download is phone to computer.
type Traffic struct {
	DownloadMbps  float64 `json:"downloadMbps"`
	UploadMbps    float64 `json:"uploadMbps"`
	DownloadBytes uint64  `json:"downloadBytes"`
	UploadBytes   uint64  `json:"uploadBytes"`
	UptimeSeconds int64   `json:"uptimeSeconds"`
}

type phoneTraffic struct {
	index                   uint32
	started, sampled        time.Time
	firstReceived, received uint64
	firstSent, sent         uint64
	downRate, upRate        float64
	measured                bool
}

// samplePhoneTraffic reads the adapter counters once per poll. Tethered traffic
// bypasses the relay, so its own metrics cannot describe it.
func (m *Manager) samplePhoneTraffic(ctx context.Context, ready map[string]bool) {
	for serial := range m.phoneTraffic {
		if !ready[serial] || !m.isSharing(serial) {
			delete(m.phoneTraffic, serial)
		}
	}
	for _, device := range m.devices {
		serial := device.Serial
		if m.phoneSwitching || !ready[serial] || !m.isSharing(serial) {
			continue
		}
		traffic := m.phoneTraffic[serial]
		if traffic == nil {
			m.mu.Unlock()
			lookup, cancel := context.WithTimeout(ctx, 2*time.Second)
			index, err := m.backend.TetherInterface(lookup, serial)
			cancel()
			m.mu.Lock()
			if err != nil || m.phoneSwitching || !m.isSharing(serial) {
				continue
			}
			traffic = &phoneTraffic{index: index}
		}
		received, sent, err := m.backend.InterfaceBytes(traffic.index)
		if err != nil {
			delete(m.phoneTraffic, serial)
			continue
		}
		now := time.Now()
		if traffic.started.IsZero() || received < traffic.received || sent < traffic.sent {
			m.phoneTraffic[serial] = &phoneTraffic{index: traffic.index, started: now, sampled: now,
				firstReceived: received, received: received, firstSent: sent, sent: sent}
			continue
		}
		if elapsed := now.Sub(traffic.sampled).Seconds(); elapsed > 0 {
			traffic.downRate = float64(received-traffic.received) * 8 / elapsed / 1e6
			traffic.upRate = float64(sent-traffic.sent) * 8 / elapsed / 1e6
		}
		traffic.received, traffic.sent, traffic.sampled, traffic.measured = received, sent, now, true
	}
}

func (m *Manager) phoneTrafficSnapshot(serial string) *Traffic {
	traffic := m.phoneTraffic[serial]
	if traffic == nil || !traffic.measured {
		return nil
	}
	return &Traffic{
		DownloadMbps:  traffic.downRate,
		UploadMbps:    traffic.upRate,
		DownloadBytes: traffic.received - traffic.firstReceived,
		UploadBytes:   traffic.sent - traffic.firstSent,
		UptimeSeconds: int64(time.Since(traffic.started).Seconds()),
	}
}
