# Deploying Clean Wash for testing (free)

This guide puts the system online for free so testers can use the app on real Android phones. Every service here has a free plan that is fine for testing. Real customers need the paid upgrades listed at the end.

```
 Android phones ──HTTPS──▶  Render (free)  ──▶  Neon (free PostgreSQL)
  (signed APK)               Clean Wash API
                                  │
                                  └──▶ Paystack / Flutterwave (test keys)
```

| Part | Service | Free plan limits |
|---|---|---|
| API server | [Render](https://render.com) web service | Sleeps after 15 min with no traffic; the first request then takes about 1 minute. 750 hours/month. |
| Database | [Neon](https://neon.tech) PostgreSQL | 0.5 GB storage, which is plenty for testing. Includes restore history. |
| Keep-awake pings | [UptimeRobot](https://uptimerobot.com) | 50 monitors, checking every 5 minutes. |
| App distribution | Google Drive / WhatsApp, or [Firebase App Distribution](https://firebase.google.com/products/app-distribution) | Free |

Total time is about 45 minutes. You need a GitHub account and your Paystack/Flutterwave **test** keys.

---

## Step 1: Put the code on GitHub (private)

The project is not in git yet. `.gitignore` already keeps these out of the repository:
- `appsettings.Development.json`, which holds your test payment keys
- signing keys
- backups and build output

```bash
cd ~/projects/LaundryPlatform
git init -b main
git add .
git status            # check: no appsettings.Development.json, no .keystore files listed
git commit -m "Clean Wash: initial version"
```

Create an **empty private** repository on github.com named `clean-wash`, then:

```bash
git remote add origin https://github.com/<your-username>/clean-wash.git
git push -u origin main
```

## Step 2: Create the database on Neon

1. Sign up at neon.tech and create a project named `laundry`.
   - Region: **AWS Europe (Frankfurt)**. It is closest to Nigeria and matches the Render region.
   - PostgreSQL version: 17.
2. On the project dashboard, click **Connect** and copy the connection string. It looks like:
   `postgresql://neondb_owner:xxxx@ep-xxxx.eu-central-1.aws.neon.tech/neondb?sslmode=require`

You don't create any tables. The API builds the database itself on first start.

## Step 3: Deploy the API on Render

1. Sign up at render.com with your GitHub account.
2. Click **New → Blueprint** and pick the `clean-wash` repo. Render reads `render.yaml` and proposes a free web service called `cleanwash-api`.
3. Fill in the values it asks for:

| Setting | What to enter |
|---|---|
| `ConnectionStrings__LaundryDb` | The Neon connection string from Step 2 |
| `PaymentGateways__PaystackSecretKey` | Paystack **test** secret key (`sk_test_…`) |
| `PaymentGateways__FlutterwaveSecretKey` | Flutterwave **test** secret key |
| `PaymentGateways__FlutterwaveWebhookHash` | Any secret phrase. Enter the same phrase in the Flutterwave dashboard (Step 4). |
| `Subscriptions__PaymentCallbackUrl` | Leave as `https://example.com` for now. You'll fix it once you have your URL. |

`Jwt__SigningKey` and `SuperAdmin__SetupKey` are generated automatically. You'll copy the setup key in Step 8.

4. Click **Apply**. The first build takes about 5–10 minutes. When it finishes, Render shows your address, e.g. `https://cleanwash-api-xxxx.onrender.com`.
5. Open `https://cleanwash-api-xxxx.onrender.com/health` in a browser. You should see `{"status":"ok"}`.
6. In Render, go to **cleanwash-api → Environment** and set `Subscriptions__PaymentCallbackUrl` to `https://cleanwash-api-xxxx.onrender.com/payment-complete`. Save; the service restarts.

## Step 4: Point Paystack and Flutterwave at your server

Use **test mode** in both dashboards while testing.

- **Paystack:** Settings → API Keys & Webhooks → *Test Webhook URL*:
  `https://cleanwash-api-xxxx.onrender.com/api/v1/subscriptions/webhooks/paystack`
- **Flutterwave:** Settings → Webhooks → URL:
  `https://cleanwash-api-xxxx.onrender.com/api/v1/subscriptions/webhooks/flutterwave`
  Set the *Secret hash* to the same phrase you entered for `FlutterwaveWebhookHash`.

Webhooks activate a subscription even if the owner closes the app straight after paying.

## Step 5: Keep the server awake (optional but recommended)

A free Render server sleeps after 15 idle minutes, and the next tester then waits about a minute. To avoid this:
1. In UptimeRobot, add a monitor: HTTP(s), URL `https://cleanwash-api-xxxx.onrender.com/health`, every 5 minutes.
2. One always-on free service uses about 720 of Render's 750 free hours per month, so this stays within the free plan.

## Step 6: Build the tester app (APK)

The signing key was created at `~/projects/LaundryPlatform-signing/`. Read `README-KEEP-SAFE.txt` there and **back up that folder**: every app update must be signed with the same key.

```bash
cd ~/projects/LaundryPlatform
export LAUNDRY_KEYSTORE=~/projects/LaundryPlatform-signing/laundry-release.keystore
export LAUNDRY_KEYSTORE_PASSWORD='<password from README-KEEP-SAFE.txt>'
scripts/build-android-release.sh https://cleanwash-api-xxxx.onrender.com
```

The result is `artifacts/CleanWash-1.0.apk` (about 37 MB), with your server address built in.

## Step 7: Get it onto testers' phones

**Option A: Google Drive or WhatsApp (simplest)**
1. Upload the APK to Google Drive (share as "Anyone with the link") or send it on WhatsApp.
2. On the phone, the tester opens the file and taps **Install**. If asked, they allow "Install unknown apps" for Drive, WhatsApp or Chrome.
3. If Play Protect warns about an unknown app, tap **More details → Install anyway**. This is normal for apps outside the Play Store.

**Option B: Firebase App Distribution (better for many testers)**
1. Create a free Firebase project, then go to **App Distribution → Android**.
2. Register the app with the package name `com.cleanwash.app`.
3. Upload the APK, add testers' emails, and click **Distribute**.
4. Testers get an email invite and are notified of each new version.

## Step 8: First-time setup on the phone

Everyone (super admin, laundry owners, cashiers and attendants) uses the same **Login / Register** page:
Welcome screen → **Get Started: Login / Register**. The app opens the right area for each person's role.

1. **Register yourself as the super admin (once, before anyone else).**
   - In Render, open **cleanwash-api → Environment** and copy the value of `SuperAdmin__SetupKey`.
   - On the Login / Register page tap **Register**, then **Register as Super Admin (Platform Owner)**.
   - Enter your name, email, a password (8+ characters, letters and numbers) and the setup key. You land on your Platform Dashboard.
   - After that only one super admin can exist. Anyone who taps that button later sees *"A super admin already exists. You can only register as a tenant"*, and the attempt is recorded in your **Settings → Security log** with their device ID and IP address. A device that forces a second owner registration, or enters 3 wrong setup keys, is barred for 30 days (**Settings → Barred devices** to lift).
   - Next time, just log in on the same page with your email and password.
   - Go to **Settings** to turn on **two-step verification**. The login page then asks for your 6-digit code.
   - Go to **Pricing** to set the annual price. Add promo codes if you want them.
2. **Your own laundry:** sign out and register it with **Register → Register as a Tenant**. Then, back in Platform Admin → **Businesses**, tap it and choose **Give free access (complimentary, never expires)**.
3. **Testers' laundries:** they tap **Register → Register as a Tenant**, pay with a Paystack/Flutterwave **test card**, then set up their price list under **More → Price List**.
4. **Staff:** each laundry owner adds cashiers and attendants under **More → Users & Staff**. Staff log in on the same page.
5. **Accounting:** **More → Accounting** (or Reports → Accounting).
   - Record **Income** and **Expenditure**: description, amount and date.
   - Filter by Today, This Week, This Month, This Year or any from/to dates.
   - **Income & Expenditure Statement (PDF)** lists every entry with S/N and shows the profit or loss. Laundry payments from invoices are added automatically.
   - **Annual Profit & Loss (PDF)**: choose *This Year*.
6. **Customers:** the **Customers** tab.
   - Search by name or phone, and add or edit customers.
   - Each customer's profile shows their orders, total spent, amount owed and last visit, with **Call** and **WhatsApp** buttons.
   - **Owing Money** lists every customer with an unpaid balance, biggest first. Tap one to send a WhatsApp payment reminder.
7. **Messaging customers:** on any invoice, **Message Customer** offers ready-made WhatsApp messages ("order received", "ready for collection", "payment reminder", "thank you"). When an order is moved to *Ready for Collection*, the app offers to tell the customer straight away. Messages open in WhatsApp for the cashier to check and send, at no cost.
8. **Overdue orders:** orders past their promised ready date show **OVERDUE** in the Orders list.

## Security checklist (do these once)

1. **Turn on two-step verification for your owner account:** Platform Admin → **Settings → Two-step verification**.
   - Install Google Authenticator, Microsoft Authenticator or Authy, add the setup key, and enter the code.
   - Write the setup key down and keep it safe, in case you lose your phone.
2. **Change the admin password** (Settings → Change My Password) to something long and unique.
3. **Rotate the test payment keys.**
   - The Paystack and Flutterwave test keys used during development were stored in a plain file on this computer.
   - Generate new keys in both dashboards before going live, and only ever put live keys in Render's environment settings.
4. **Back up the signing key folder** `~/projects/LaundryPlatform-signing/`.
5. **Make the GitHub repository private** (github.com → the repository → Settings → General → Danger Zone → Change visibility). It is currently public. It contains no passwords or keys, but there is no reason to publish the code.
6. **Review the security logs** now and then.
   - Platform Admin → Settings → **Security log** shows admin sign-ins and failed attempts, price changes, free access and suspensions.
   - Each business admin has their own log under **More → Security Log**: staff changes, price changes, discounts and cancellations.

**What protects the system:**
- **Sign-in:** one login page for every role. 5 wrong passwords lock an account (15 min; 30 min for the admin). Each address is limited to 10 sign-in attempts per minute. Passwords need 8+ characters with letters and numbers, and common passwords are refused.
- **Sessions:** changing a password, role or active status instantly signs that person out of every phone. **More → Sign Out of All Devices** (or Settings for the super admin) does the same at any time, e.g. after a phone is lost or stolen.
- **Business data:** every business only ever sees its own data. Prices and payments are decided by the server, and subscriptions only activate after Paystack or Flutterwave confirms the payment.
- **The app:**
  - The sign-in token and account details are kept in the phone's encrypted storage and are never included in phone backups.
  - Release builds use HTTPS only, and their server address is built in and cannot be changed, so nobody can point a phone at a fake server.
  - Invoice and report files saved for sharing are deleted on sign-out and after a day.
  - **App Lock (PIN):** each person can turn it on under **More → App Lock**. The app then asks for the PIN every time it opens and after it has been in the background (immediately, or after 1, 5 or 15 minutes). 5 wrong PINs sign the person out. Recommended for shared counter phones.
- **Rate limits for testing:** they can be raised with the `RateLimits__AuthPerMinute`, `RateLimits__QuotePerMinute` and `RateLimits__GeneralPerMinute` environment settings, for load tests only.

**Locked out of the owner account** (forgot your password and lost your authenticator phone)?
1. In Render, add `SuperAdmin__RecoveryPassword` with a new strong password, and save. The service restarts.
2. Sign in with that password. Two-step verification will be off and all bars lifted.
3. **Delete the setting straight away**, then set a new password and turn two-step verification back on.

## Updating

- **Server:** `git push`. Render redeploys automatically in about 5 minutes. Database changes are applied on start.
- **App:**
  1. In `src/Mobile/Laundry.Mobile/Laundry.Mobile.csproj`, increase `ApplicationVersion` (2, 3, …) and `ApplicationDisplayVersion` (1.1, …).
  2. Run the Step 6 command again.
  3. Share the new APK. Phones install it over the old one and keep their data.

---

## Before launching to real customers

**Hosting and payments**
- **Paid hosting, so the server never sleeps:** for example Render Starter (about $7/month) and Neon Launch (about $19/month), or a Nigerian/European VPS.
- **Live payment keys:** switch to Paystack/Flutterwave **live** keys, and set the live webhook URLs.
- **Custom domain** for the API (e.g. `api.yourbrand.ng`), then rebuild the APK with that address.

**Backups**
- Free Render disks are wiped on every redeploy, so the nightly in-app backup is disabled there (`Backups__Enabled=false`).
- Use Neon's restore history, or a paid disk with backups enabled.

**App identity and Play Store** (decide these before the first Play Store upload; they cannot change later)
- **Package name:** currently `com.cleanwash.app`. If you own a domain (e.g. `cleanwash.ng`), you may prefer `ng.cleanwash.app`. Change it in `Laundry.Mobile.csproj` before the first Play Store upload.
- **App name and icon:** the app is called **Clean Wash** and has a droplet icon. Before going public, check that the name is not already taken on Google Play or registered as a trademark in Nigeria.
- **Play Store listing:** a Google Play developer account ($25 one-time) gives you Internal and Closed testing, then production. Build an `.aab` instead of an `.apk` for the store.
- **Privacy policy:** a short page explaining what customer data you store. Google Play requires one.

---

## Running everything locally (developers)

```bash
# Terminal 1: API (needs PostgreSQL running locally)
cp src/Backend/Laundry.Api/appsettings.Development.example.json src/Backend/Laundry.Api/appsettings.Development.json   # first time only, then fill in test keys
cd src/Backend/Laundry.Api && dotnet run --launch-profile http

# Terminal 2: Android emulator + app
~/Library/Android/sdk/emulator/emulator -avd LaundryPixel7 -no-snapshot-load &
cd src/Mobile/Laundry.Mobile && dotnet build -t:Run -f net11.0-android -p:EmbedAssembliesIntoApk=true
```

**Emulator tip:** if the keyboard does not appear when tapping a field, the emulator is treating mouse clicks as a stylus. Turn it off with:

```bash
adb shell settings put secure stylus_handwriting_enabled 0
```
