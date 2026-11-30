# CaDesk Free Deployment Guide (Lifetime ₹0 PaaS)

Because CaDesk uses **Two-Lock PostgreSQL Row-Level Security**, ASP.NET Core **Data Protection keys** (for MFA & firm secrets), and `SameSite=Strict` refresh cookies on `/api/auth`, this folder provides a single-container image ([Dockerfile](./Dockerfile)) that:
- Serves the built React/Vite SPA and `.NET 10` API on the **same origin** and `$PORT`.
- Persists Data Protection keys in PostgreSQL (`DataProtection__Storage=Postgres`, migration `0074_dp_keys.sql`) so free containers that sleep or redeploy **never lose MFA or Razorpay secrets**.
- Keeps `Observability__ExposeMetrics=false` so `/metrics` stays off the public internet.

> **Important limitation on 512 MB free tiers:** ClamAV needs ~1.5 GB RAM, so free PaaS deployments set `Documents__Scan__Mode=None` (no antivirus scan on uploads). Use this free setup for demos, testing, or staging—not untrusted client production uploads.

---

## Path A — Zero-Card Compute: Render Web Service + Neon + Cloudflare R2

1. **Create a lifetime-free PostgreSQL database on Neon** (<https://neon.tech>, 1 GB free):
   - Create a project (closest Asia region: Singapore `ap-southeast-1`).
   - Open the **SQL Editor** and run [db-init-paas.sql](./db-init-paas.sql) after replacing `CHANGE_ME_OWNER_STRONG_PW_32_CHARS` and `CHANGE_ME_APP_STRONG_PW_32_CHARS`.
   - Copy the direct (non-pooler) Neon host and build two connection strings:
     - `ConnectionStrings__Owner`: `Host=<neon-host>;Port=5432;Database=neondb;Username=cadesk_owner;Password=<OWNER_PW>;SSL Mode=Require;Trust Server Certificate=true`
     - `ConnectionStrings__App`: `Host=<neon-host>;Port=5432;Database=neondb;Username=cadesk_app;Password=<APP_PW>;SSL Mode=Require;Trust Server Certificate=true`
2. **Create a lifetime-free S3 bucket on Cloudflare R2** (10 GB/mo free, \$0 egress):
   - Create a bucket (e.g. `cadesk-documents`) and an R2 API token (Object Read & Write).
   - Note your endpoint `https://<account-id>.r2.cloudflarestorage.com`, region `auto`, Access Key, and Secret Key.
   - *(Quick demo alternative without R2: set `Documents__Storage=Local` and `Documents__StoragePath=/documents`, noting Render restarts wipe `/documents`.)*
3. **Set up free SMTP email** (required by `StartupGuards`):
   - **Brevo** (300 emails/day free), **SendGrid**, or a **Gmail App Password** (`smtp.gmail.com`, port `587`).
4. **Deploy on Render** (Blueprint at repository root [render.yaml](../../render.yaml)):
   - Push this repo to GitHub, open Render Dashboard → **New → Blueprint**, select your repo, and fill in the prompted `sync: false` secrets (`ConnectionStrings__*`, `Documents__S3__*`, `Notifications__Email__*`).
   - Wait for `/health/ready` to go green. *(Render Free sleeps after 15 min idle; first wake-up takes ~45–60s.)*

---

## Path B — Lifetime-Free in **India (Mumbai)**: Google Cloud Run + Supabase + Cloudflare R2

If you want India residency (`asia-south1` / `ap-south-1`), attach a GCP billing account (stays ₹0 within Cloud Run's monthly free quota: 2M requests, 240k vCPU-sec, 450k GiB-sec/month):

1. **Create a free Supabase project in Mumbai (`ap-south-1`):**
   - Run [db-init-paas.sql](./db-init-paas.sql) in Supabase SQL Editor.
   - Use the **Session mode / Direct** PostgreSQL host (`5432`) for `cadesk_owner` and `cadesk_app`.
   - Add a free external uptime ping (e.g. every 24h to `/api/health/db`) so Supabase never auto-pauses after 7 days of inactivity.
2. **Build & deploy to Cloud Run (`asia-south1`) using `gcloud`:**
   ```bash
   gcloud config set run/region asia-south1
   gcloud builds submit cadesk --config=- <<'EOF'
   steps:
   - name: gcr.io/cloud-builders/docker
     args: ['build', '-f', 'deploy/free/Dockerfile', '-t', 'asia-south1-docker.pkg.dev/$PROJECT_ID/cadesk/app:latest', '.']
   images: ['asia-south1-docker.pkg.dev/$PROJECT_ID/cadesk/app:latest']
   EOF

   gcloud run deploy cadesk \
     --image asia-south1-docker.pkg.dev/$PROJECT_ID/cadesk/app:latest \
     --region asia-south1 \
     --platform managed \
     --allow-unauthenticated \
     --memory 512Mi \
     --max-instances 1 \
     --set-env-vars "ASPNETCORE_ENVIRONMENT=Production,DataProtection__Storage=Postgres,ForwardedHeaders__TrustProxyHeaders=true,Observability__MetricsPort=0,Observability__ExposeMetrics=false,Documents__Storage=S3,Documents__S3__Region=auto,Documents__Scan__Mode=None,Notifications__Email__Mode=Smtp,Notifications__Email__Port=587,Notifications__Email__EnableSsl=true"
   ```
   Then attach your secrets (`ConnectionStrings__Owner`, `ConnectionStrings__App`, `Jwt__SigningKey`, `Documents__S3__*`, `Notifications__Email__*`) via Cloud Run Environment Variables / Secret Manager.
