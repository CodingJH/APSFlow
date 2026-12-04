# 클라우드 배포 가이드 (Oracle Cloud 무료 VM)

Oracle Cloud Always Free의 ARM VM 1대에 Docker Compose로 **Oracle Free + APSFlow.Web + Caddy**를 띄운다.

```
인터넷 ─▶ Caddy (80/443, 자동 HTTPS) ─▶ APSFlow.Web (8080) ─▶ Oracle Free (1521, 외부 비공개)
```

## 1. VM 만들기 (Oracle Cloud 콘솔)

1. **Compute → Instances → Create instance**
2. **Image**: Canonical Ubuntu 24.04
3. **Shape**: Ampere `VM.Standard.A1.Flex` — 2 OCPU / 12 GB (Always Free 한도 : 합계 4 OCPU / 24 GB)
4. **SSH keys**: "Generate a key pair" → **개인 키 저장** (분실하면 접속 불가)
5. 생성 후 **Public IP** 확인

> ARM 자리가 없다는 오류(Out of capacity)가 나면 잠시 후 다시 시도하거나 다른 가용 도메인(AD)을 선택한다.

## 2. 포트 열기

**콘솔**: 인스턴스의 Subnet → Security List → **Add Ingress Rules**

| Source CIDR | Protocol | Port |
|---|---|---|
| 0.0.0.0/0 | TCP | 80 |
| 0.0.0.0/0 | TCP | 443 |

**VM 내부 방화벽** (Oracle Cloud의 Ubuntu 이미지는 기본으로 막혀 있음) — 3단계에서 접속 후 실행 :

```bash
sudo iptables -I INPUT 6 -m state --state NEW -p tcp --dport 80 -j ACCEPT
sudo iptables -I INPUT 6 -m state --state NEW -p tcp --dport 443 -j ACCEPT
sudo netfilter-persistent save
```

## 3. 접속 (Windows PowerShell)

```powershell
# 개인 키 권한을 본인만 읽도록 제한 (안 하면 ssh가 키 사용을 거부)
icacls "$HOME\.ssh\apsflow.key" /inheritance:r /grant:r "$($env:USERNAME):R"
ssh -i "$HOME\.ssh\apsflow.key" ubuntu@<PUBLIC_IP>
```

## 4. Docker 설치 (VM)

```bash
sudo apt update
sudo apt install -y docker.io docker-compose-v2 git
sudo usermod -aG docker $USER   # 이후 재접속하면 sudo 없이 docker 사용
exit
```

## 5. 배포 (VM)

```bash
git clone https://github.com/CodingJH/APSFlow.git
cd APSFlow
cp .env.example .env

# 무작위 비밀번호 생성 → .env에 붙여 넣기 (특수문자 ; " 는 피한다)
openssl rand -base64 24 | tr -dc 'A-Za-z0-9' | head -c 20; echo
nano .env

docker compose up -d --build
docker compose logs -f web      # "DB 초기화 확인 완료"가 보이면 준비 끝 (Ctrl+C로 로그 종료)
```

첫 실행은 이미지 다운로드와 DB 생성 때문에 몇 분 걸린다. 브라우저에서 `http://<PUBLIC_IP>` 접속.

## 6. 도메인 연결

1. 도메인 DNS 관리 화면에서 **A 레코드** 추가 : `apsflow` (또는 `@`) → `<PUBLIC_IP>`
2. 전파 확인 : `nslookup apsflow.example.com`
3. VM의 `.env`에서 `SITE_ADDRESS=apsflow.example.com`으로 변경 후

```bash
docker compose up -d
```

Caddy가 Let's Encrypt 인증서를 자동 발급하고 `https://apsflow.example.com`으로 서비스한다.

## 운영 명령

```bash
docker compose ps                         # 상태
docker compose logs -f web                # 웹 로그
git pull && docker compose up -d --build  # 새 버전 배포
docker compose down                       # 중지 (데이터는 볼륨에 유지)
```
