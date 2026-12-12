// Stub speech server for checking the TV game's speech clip cache and prefetch (tools/prefetch-check/check.ps1): /health and a streamed sine tone on /speak.
// Every /speak line shows how many requests are active and the maximum seen, so the prefetch concurrency cap can be read from the log.
package main

import (
	"sync/atomic"
	"encoding/binary"
	"encoding/json"
	"flag"
	"fmt"
	"hash/fnv"
	"math"
	"net/http"
	"time"
)

var active, maxActive int64

func main() {
	addr := flag.String("addr", "127.0.0.1:8799", "listen address")
	delay := flag.Duration("delay", 80*time.Millisecond, "time to first chunk")
	flag.Parse()
	http.HandleFunc("/health", func(w http.ResponseWriter, r *http.Request) {
		fmt.Printf("%s GET /health key=%q\n", time.Now().Format("15:04:05.000"), r.Header.Get("X-PE-Key"))
		w.Header().Set("Content-Type", "application/json")
		w.Write([]byte(`{"ok":true,"model":"stub"}`))
	})
	http.HandleFunc("/speak", func(w http.ResponseWriter, r *http.Request) {
		var req struct {
			Voice, Lang, Level, Text string
			Seed                     *int
			Sample                   bool
		}
		if err := json.NewDecoder(r.Body).Decode(&req); err != nil {
			http.Error(w, err.Error(), 400)
			return
		}
		n := atomic.AddInt64(&active, 1)
		defer atomic.AddInt64(&active, -1)
		for {
			m := atomic.LoadInt64(&maxActive)
			if n <= m || atomic.CompareAndSwapInt64(&maxActive, m, n) {
				break
			}
		}
		fmt.Printf("%s POST /speak active=%d max=%d voice=%s lang=%s level=%s sample=%v text=%q\n", time.Now().Format("15:04:05.000"), n, atomic.LoadInt64(&maxActive), req.Voice, req.Lang, req.Level, req.Sample, req.Text)
		h := fnv.New32a()
		h.Write([]byte(req.Voice))
		freq := 180.0 + float64(h.Sum32()%300)
		if req.Level == "shouting" || req.Level == "dramatic" {
			freq *= 1.4
		}
		secs := math.Min(4.0, 0.7+0.12*float64(len([]rune(req.Text))))
		const rate = 24000
		w.Header().Set("Content-Type", "application/octet-stream")
		w.Header().Set("X-Sample-Rate", "24000")
		w.Header().Set("X-Voice", req.Voice)
		w.WriteHeader(200)
		fl := w.(http.Flusher)
		fl.Flush()
		time.Sleep(*delay)
		total := int(secs * rate)
		chunk := 2400
		for i := 0; i < total; i += chunk {
			n := chunk
			if i+n > total {
				n = total - i
			}
			buf := make([]byte, n*2)
			for j := 0; j < n; j++ {
				t := float64(i+j) / rate
				env := math.Min(1, math.Min(t/0.02, (secs-t)/0.05))
				v := int16(8000 * env * math.Sin(2*math.Pi*freq*t))
				binary.LittleEndian.PutUint16(buf[j*2:], uint16(v))
			}
			if _, err := w.Write(buf); err != nil {
				fmt.Printf("%s   write failed at %.2fs (client gone)\n", time.Now().Format("15:04:05.000"), float64(i)/rate)
				return
			}
			fl.Flush()
			select {
			case <-r.Context().Done():
				fmt.Printf("%s   client cancelled at %.2fs of %.2fs\n", time.Now().Format("15:04:05.000"), float64(i)/rate, secs)
				return
			case <-time.After(60 * time.Millisecond): // 100 ms of audio per 60 ms: faster than real time, like RTF 0.6
			}
		}
		fmt.Printf("%s   done %.2fs\n", time.Now().Format("15:04:05.000"), secs)
	})
	fmt.Println("stub listening on", *addr)
	if err := http.ListenAndServe(*addr, nil); err != nil {
		fmt.Println(err)
	}
}
