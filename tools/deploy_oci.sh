#!/usr/bin/env bash
# 오라클 클라우드(etherion-oci) 서버 운영 도구
#   ./tools/deploy_oci.sh              git pull 반영 + 서버 재시작 + 동작 확인
#   ./tools/deploy_oci.sh status       서버 · 사양 · 메모리 · 월 트래픽 · 최근 로그 확인
#   ./tools/deploy_oci.sh scale-max    현재 서버를 무료 최대치(4코어·24GB)로 즉시 확장 시도 (IP·데이터 그대로 유지)
#   ./tools/deploy_oci.sh backup       오라클 서버 백업 생성 후 이 맥 ~/ETHERION-backup/ 으로 내려받기
#   ./tools/deploy_oci.sh domain <도메인>  내 도메인으로 Caddy 자동 HTTPS 전환 + server.txt 갱신
#   ./tools/deploy_oci.sh resume       8TB 트래픽 차단기로 멈춘 외부 접속(Caddy) 다시 열기
#   ./tools/deploy_oci.sh migrate <새IP>  새 오라클 서버로 데이터·설정·차단기 통째로 이사
set -euo pipefail
cd "$(dirname "$0")/.."
# 오라클 계정 ID(OCID · 키 지문)는 git에 올리지 않는 tools/oci.env 에 둔다
if [ -f tools/oci.env ]; then set -a; . tools/oci.env; set +a; fi
HOST="${OCI_HOST:-etherion-oci}"
IP="$(ssh -G "$HOST" 2>/dev/null | awk '/^hostname / {print $2}' || echo "155.248.188.143")"
CUR_URL="$(grep -E '^https?://' tools/desktop/server.txt | head -n1 || echo "https://${IP//./-}.sslip.io")"

cmd="${1:-deploy}"

case "$cmd" in
  deploy)
    echo "1) 오라클 서버 코드 갱신 및 재시작..."
    ssh "$HOST" '
      set -e
      cd /opt/etherion
      git fetch origin main
      git reset --hard origin/main
      sudo systemctl restart etherion.service
      sleep 2
      sudo systemctl is-active etherion.service
    '
    echo "2) 외부 HTTPS 응답 확인 ($CUR_URL/api/hello)..."
    curl -fsS "$CUR_URL/api/hello" && echo ""
    ;;

  status)
    ssh "$HOST" '
      echo "=== 서비스 ==="
      sudo systemctl status etherion.service --no-pager | head -n 14
      echo "=== CPU · 메모리 · 디스크 ==="
      echo "CPU 코어: $(nproc)개 ($(uname -m))"
      free -h
      df -h /
      echo "=== 월간 트래픽 (8TB 자동 차단기) ==="
      node /opt/etherion/server/traffic_guard.js --status 2>/dev/null || true
      echo "=== 최근 로그 ==="
      sudo journalctl -u etherion.service -n 15 --no-pager
    '
    ;;

  scale-max)
    node -e '
      const fs = require("fs"), crypto = require("crypto");
      const tenancy = process.env.OCI_TENANCY, user = process.env.OCI_USER;
      const fp = process.env.OCI_FINGERPRINT, instId = process.env.OCI_INSTANCE;
      if (!tenancy || !user || !fp || !instId) { console.error("tools/oci.env 에 OCI_TENANCY · OCI_USER · OCI_FINGERPRINT · OCI_INSTANCE 를 적어 두세요 (git에 올리지 않음)"); process.exit(1); }
      const key = fs.readFileSync(process.env.HOME + "/.ssh/oci_api_key.pem", "utf8");
      const keyId = `${tenancy}/${user}/${fp}`;

      async function oci(method, urlStr, bodyObj) {
        const u = new URL(urlStr), date = new Date().toUTCString();
        const target = `${method.toLowerCase()} ${u.pathname}${u.search}`;
        const headers = { date, host: u.host };
        let signHeaders = ["(request-target)", "date", "host"], body;
        if (bodyObj !== undefined) {
          body = JSON.stringify(bodyObj);
          headers["x-content-sha256"] = crypto.createHash("sha256").update(body).digest("base64");
          headers["content-type"] = "application/json";
          headers["content-length"] = String(Buffer.byteLength(body));
          signHeaders.push("x-content-sha256", "content-type", "content-length");
        }
        const signingStr = signHeaders.map(h => h === "(request-target)" ? `(request-target): ${target}` : `${h}: ${headers[h]}`).join("\n");
        const sig = crypto.sign("RSA-SHA256", Buffer.from(signingStr), key).toString("base64");
        headers["authorization"] = `Signature version="1",keyId="${keyId}",algorithm="rsa-sha256",headers="${signHeaders.join(" ")}",signature="${sig}"`;
        const r = await fetch(urlStr, { method, headers, body });
        const txt = await r.text();
        let json; try { json = JSON.parse(txt); } catch (_) { json = txt; }
        if (!r.ok) throw new Error(`${r.status}: ${txt}`);
        return json;
      }

      (async () => {
        const cur = await oci("GET", `https://iaas.ap-tokyo-1.oraclecloud.com/20160918/instances/${instId}`);
        const curC = cur.shapeConfig.ocpus, curM = cur.shapeConfig.memoryInGBs;
        console.log(`현재 서버 사양: ${curC} OCPU / ${curM} GB RAM (${cur.lifecycleState})`);
        if (curC >= 4 && curM >= 24) { console.log("이미 무료 최대치(4 OCPU / 24 GB)입니다!"); return; }
        for (const [c, m] of [[4, 24], [3, 18], [2, 12]]) {
          if (c <= curC) break;
          try {
            await oci("PUT", `https://iaas.ap-tokyo-1.oraclecloud.com/20160918/instances/${instId}`, {
              shape: "VM.Standard.A1.Flex",
              shapeConfig: { ocpus: c, memoryInGBs: m }
            });
            console.log(`성공! ${c} OCPU / ${m} GB RAM으로 확장 반영 중입니다(약 30초 재부팅 후 자동 복구, IP 동일).`);
            return;
          } catch (e) {
            console.log(`  ${c} OCPU / ${m} GB 슬롯 대기 중 (Out of host capacity)`);
          }
        }
        console.log("지금은 도쿄 호스트 여분 코어가 꽉 차 있어 현재 사양을 유지합니다. 나중에 다시 실행해 보세요.");
      })().catch(e => { console.error(e.message); process.exit(1); });
    '
    ;;

  backup)
    mkdir -p "$HOME/ETHERION-backup"
    remote_file="$(ssh "$HOST" 'node /opt/etherion/server/backup.js >/dev/null && ls -1t ~/ETHERION-backup/etherion-server-*.tar.gz | head -n1')"
    scp "$HOST:$remote_file" "$HOME/ETHERION-backup/"
    chmod 600 "$HOME/ETHERION-backup/$(basename "$remote_file")"
    echo "백업 내려받기 완료: $HOME/ETHERION-backup/$(basename "$remote_file")"
    ;;

  resume)
    ssh "$HOST" 'sudo systemctl enable --now caddy.service && sudo systemctl is-active caddy.service'
    echo "외부 접속(Caddy)을 다시 열었습니다: $CUR_URL"
    ;;

  domain)
    dom="${2:-}"
    if [ -z "$dom" ]; then
      echo "사용법: ./tools/deploy_oci.sh domain <도메인>   (예: ./tools/deploy_oci.sh domain play.etherion.kr)"
      exit 1
    fi
    dom="${dom#https://}"
    dom="${dom#http://}"
    dom="${dom%/}"
    sslip="${IP//./-}.sslip.io"
    ssh "$HOST" "sudo tee /etc/caddy/Caddyfile >/dev/null <<EOF
$dom, $sslip {
	reverse_proxy 127.0.0.1:8787 {
		header_up X-Forwarded-For {remote_host}
	}
}

http://$IP {
	redir https://$dom{uri} 302
}
EOF
sudo systemctl reload caddy.service"
    printf '# PC · 모바일 앱이 켜질 때 붙을 서버 (build_exe.py · build_apk.py · copy_game.sh가 읽음). 비우거나 --offline이면 혼자 도는 앱\nhttps://%s\n' "$dom" > tools/desktop/server.txt
    sleep 3
    curl -fsS "https://$dom/api/hello" && echo ""
    echo "도메인 연결 완료: https://$dom"
    ;;

  migrate)
    new_ip="${2:-}"
    if [ -z "$new_ip" ]; then
      echo "사용법: ./tools/deploy_oci.sh migrate <새_오라클_공인IP>"
      exit 1
    fi
    echo "1) 기존 서버($IP) 정지 후 최종 데이터 백업..."
    mkdir -p "$HOME/ETHERION-backup"
    ssh "$HOST" 'sudo systemctl stop etherion.service caddy.service'
    remote_file="$(ssh "$HOST" 'node /opt/etherion/server/backup.js >/dev/null && ls -1t ~/ETHERION-backup/etherion-server-*.tar.gz | head -n1')"
    bundle="$HOME/ETHERION-backup/$(basename "$remote_file")"
    scp "$HOST:$remote_file" "$bundle"
    chmod 600 "$bundle"

    echo "2) 새 서버($new_ip)에 Node 22 · Caddy · vnstat · 방화벽 설치..."
    ssh -o StrictHostKeyChecking=accept-new -i ~/.ssh/etherion_oci "ubuntu@$new_ip" '
      set -e
      sudo DEBIAN_FRONTEND=noninteractive apt-get update -qq
      sudo DEBIAN_FRONTEND=noninteractive apt-get install -y -qq curl git caddy vnstat iptables-persistent
      if ! command -v node >/dev/null; then
        curl -fsSL https://deb.nodesource.com/setup_22.x | sudo -E bash -
        sudo DEBIAN_FRONTEND=noninteractive apt-get install -y -qq nodejs
      fi
      sudo iptables -D INPUT -p tcp --dport 80 -j ACCEPT 2>/dev/null || true
      sudo iptables -D INPUT -p tcp --dport 443 -j ACCEPT 2>/dev/null || true
      sudo iptables -D INPUT -p udp --dport 443 -j ACCEPT 2>/dev/null || true
      sudo iptables -I INPUT 2 -p tcp --dport 80 -j ACCEPT
      sudo iptables -I INPUT 3 -p tcp --dport 443 -j ACCEPT
      sudo iptables -I INPUT 4 -p udp --dport 443 -j ACCEPT
      sudo netfilter-persistent save
      sudo systemctl enable --now vnstat
      sudo mkdir -p /opt/etherion && sudo chown -R ubuntu:ubuntu /opt/etherion
      if [ ! -d /opt/etherion/.git ]; then
        git clone https://github.com/aidanwhite-named/ETHERION.git /opt/etherion
      else
        git -C /opt/etherion fetch origin main && git -C /opt/etherion reset --hard origin/main
      fi
    '

    echo "3) 백업 복원 및 8TB 안전차단기 · systemd · Caddy 가동..."
    scp -i ~/.ssh/etherion_oci "$bundle" "ubuntu@$new_ip:/tmp/restore.tar.gz"
    scp -i ~/.ssh/etherion_oci server/traffic_guard.js "ubuntu@$new_ip:/opt/etherion/server/traffic_guard.js"
    new_sslip="${new_ip//./-}.sslip.io"
    ssh -i ~/.ssh/etherion_oci "ubuntu@$new_ip" "
      set -e
      cd /opt/etherion
      node server/backup.js restore /tmp/restore.tar.gz
      rm -f /tmp/restore.tar.gz
      chmod +x /opt/etherion/server/traffic_guard.js
      sudo tee /etc/systemd/system/etherion.service >/dev/null <<'EOS'
[Unit]
Description=ETHERION Game Server
After=network-online.target
Wants=network-online.target

[Service]
Type=simple
User=ubuntu
Group=ubuntu
WorkingDirectory=/opt/etherion
ExecStart=/usr/bin/node /opt/etherion/server/server.js --no-open
Restart=always
RestartSec=3
Environment=NODE_ENV=production

[Install]
WantedBy=multi-user.target
EOS
      sudo tee /etc/caddy/Caddyfile >/dev/null <<EOF
$new_sslip {
	reverse_proxy 127.0.0.1:8787 {
		header_up X-Forwarded-For {remote_host}
	}
}

http://$new_ip {
	redir https://$new_sslip{uri} 302
}
EOF
      sudo systemctl daemon-reload
      sudo systemctl enable --now etherion.service
      sudo systemctl enable --now caddy.service
      sudo systemctl reload caddy.service
      (crontab -l 2>/dev/null | grep -vE 'backup.js|traffic_guard.js' || true;
       echo '0 4 * * * /usr/bin/node /opt/etherion/server/backup.js >/dev/null 2>&1';
       echo '*/5 * * * * /usr/bin/node /opt/etherion/server/traffic_guard.js >/dev/null 2>&1') | crontab -
    "

    cat > ~/.ssh/config <<EOF
Host etherion-oci
  HostName $new_ip
  User ubuntu
  IdentityFile ~/.ssh/etherion_oci
  StrictHostKeyChecking accept-new
EOF
    chmod 600 ~/.ssh/config
    printf '# PC · 모바일 앱이 켜질 때 붙을 서버 (build_exe.py · build_apk.py · copy_game.sh가 읽음). 비우거나 --offline이면 혼자 도는 앱\nhttps://%s\n' "$new_sslip" > tools/desktop/server.txt
    sleep 6
    curl -fsS "https://$new_sslip/api/hello" && echo ""
    echo "새 서버 이사 완료: https://$new_sslip"
    ;;

  *)
    echo "사용법: $0 [deploy|status|scale-max|backup|domain <도메인>|resume|migrate <새IP>]"
    exit 1
    ;;
esac
