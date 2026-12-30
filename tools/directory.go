package main

import (
	"crypto/tls"
	"fmt"
	"io"
	"log"
	"net"
	"os"
	"time"
)

// Fixed endpoint only. GVPN checks HTTP status and Content-Length before parsing.
func main() {
	const host = "www.vpngate.net"
	deadline := time.Now().Add(30 * time.Second)
	conn, err := tls.DialWithDialer(&net.Dialer{Deadline: deadline}, "tcp", host+":443", &tls.Config{ServerName: host, MinVersion: tls.VersionTLS12})
	if err != nil {
		log.Fatal(err)
	}
	defer conn.Close()
	if err := conn.SetDeadline(deadline); err != nil {
		log.Fatal(err)
	}
	if _, err := fmt.Fprintf(conn, "GET /api/iphone/ HTTP/1.0\r\nHost: %s\r\nConnection: close\r\n\r\n", host); err != nil {
		log.Fatal(err)
	}
	const limit = 16 << 20
	n, err := io.Copy(os.Stdout, io.LimitReader(conn, limit+1))
	if n > limit {
		log.Fatal("directory too large")
	}
	// Some VPN Gate servers close without TLS close_notify.
	if err != nil && err != io.ErrUnexpectedEOF {
		log.Fatal(err)
	}
}
