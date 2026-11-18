# KasMateAPI

This PHP REST API is the server-side data layer for Class Finance. The XAMPP deployment lives
at `D:\xampp\htdocs\KasMateAPI`; this folder is the versioned source in the repository.

## Desktop endpoints

- `GET desktop/health.php` checks that the API and MariaDB are available.
- `GET classes/list.php` returns the existing classes for website selection.
- `POST auth/register.php` creates a teacher account; the API always assigns the `wali_kelas` role.
- `POST students/set_android_password.php` lets staff set or reset a student's Android password.
- `POST auth/login.php` verifies the existing bcrypt account and issues a bearer token.
- `POST android/login.php` signs a student into the Android API.
- `POST android/devices/register.php` registers an authenticated student's Firebase installation ID.
- `GET android/payment-requests.php` lists a student's payment requests and review state.
- `POST android/payment-submit.php` submits the outstanding bill amount, payment method, and required image or PDF proof for admin review.
- `GET desktop/payment-requests.php` lists pending requests for Admin/Bendahara desktop accounts.
- `GET desktop/payment-proof.php?id={id}` streams a protected payment proof image or PDF to desktop reviewers.
- `POST desktop/payment-review.php` approves or rejects a request; approval writes the income transaction atomically.
- `GET android/me.php`, `android/bills.php`, `android/transactions.php`, and `android/notifications.php` return only the signed-in student's data.
- `GET android/summary.php` returns the signed-in student's class balance and class expenses.
- `POST android/notifications/read.php` marks one of that student's notifications as read.
- `POST android/logout.php` revokes the current student token.
- `POST auth/update_profile.php` verifies the current password before changing a staff username or password.
- `GET desktop/snapshot.php` returns the signed-in user's class data.
- `POST desktop/sync.php` saves a batch of desktop changes in one MariaDB transaction.
- `POST auth/logout.php` revokes the current token.

Responses use `{ "success": true, "data": ..., "error": null }`. Queries use PDO prepared
statements. Password hashes stay on the PHP host. Admin and Bendahara can access all classes;
Wali Kelas data is limited to the assigned class.

## Route reference

All paths below are relative to the API base URL. The desktop client uses the health, auth,
snapshot, and sync routes. Teacher registration and class creation support the website flow. The
remaining student, kas, and transaction routes are older direct endpoints retained for
compatibility; prefer the snapshot and sync endpoints for desktop data.

| Method | Route | Auth | Request fields |
| --- | --- | --- | --- |
| GET | `desktop/health.php` | None | — |
| GET | `classes/list.php` | None | — |
| POST | `auth/register.php` | None | `name`, `username`, `password`; optional `className` and `academicYear` together |
| POST | `auth/login.php` | None | `username`, `password` |
| POST | `auth/logout.php` | Bearer token | — |
| POST | `auth/update_profile.php` | Bearer token | `currentPassword`, `username`, optional `newPassword` |
| POST | `classes/create.php` | Bearer token | `name`, `academicYear`; optional `schoolName` |
| POST | `classes/assign.php` | Bearer token | `classId` and exactly one of `studentId` or `teacherId` |
| POST | `students/set_android_password.php` | Staff bearer token | `studentId`, `password` |
| POST | `android/login.php` | None | `name`, `password`, optional `nis` if names are duplicated |
| GET | `android/me.php` | Student bearer token | — |
| GET | `android/bills.php` | Student bearer token | — |
| GET | `android/summary.php` | Student bearer token | — |
| GET | `android/transactions.php` | Student bearer token | — |
| GET | `android/notifications.php` | Student bearer token | — |
| POST | `android/notifications/read.php` | Student bearer token | `notificationId` |
| POST | `android/logout.php` | Student bearer token | Optional `installationId` to remove this device's push registration |
| POST | `android/devices/register.php` | Student bearer token | `installationId` |
| GET | `android/payment-requests.php` | Student bearer token | — |
| POST | `android/payment-submit.php` | Student bearer token | Multipart: `billStudentId`, `paymentMethod`, `proofFileName`, `proof` image or PDF |
| GET | `desktop/payment-requests.php` | Admin/Bendahara bearer token | — |
| GET | `desktop/payment-proof.php?id={id}` | Admin/Bendahara bearer token | Query: `id` |
| POST | `desktop/payment-review.php` | Admin/Bendahara bearer token | `requestId`, `decision` (`approve`/`reject`), optional `reviewNote` |
| GET | `desktop/snapshot.php` | Bearer token | — |
| POST | `desktop/sync.php` | Bearer token | `classes`, `schedules`, `staff`, `students`, `bills`, `billStudents`, `transactions`, `notifications`; each contains `upserts` and `deletes` |
| GET | `students/list.php` | Bearer token | — |
| GET | `students/detail.php?id={id}` | Bearer token | Query: `id` |
| POST | `students/create.php` | Staff bearer token | `nama`, `owed`; optional `nis` and `classId` |
| POST | `students/pay.php` | Bearer token | `student_id`, `amount` |
| GET | `kas/balance.php` | Bearer token | — |
| POST | `kas/add.php` | Bearer token | `amount`, `note` |
| POST | `kas/withdraw.php` | Bearer token | `amount`, `note` |
| GET | `transaksi/history.php` | Bearer token | — |

Public registration always creates a `wali_kelas` teacher account. The request cannot select its
role. If both `className` and `academicYear` are supplied, registration creates that class and
assigns it to the teacher in the same database transaction. Admin accounts remain
administrator-managed.

`POST classes/create.php` is available to Admin, Bendahara, and Wali Kelas accounts. A Wali Kelas
account without a class is automatically assigned to the class it creates; a teacher already
assigned to a class receives HTTP 409. Admin and Bendahara create unassigned classes.

`POST students/create.php` can attach a new student to a class in the same request. Wali Kelas
accounts can create students only in their assigned class; Admin and Bendahara can choose any
existing class. Omitting `classId` preserves the older unassigned-student behavior.

`POST classes/assign.php` assigns an existing class to one student or teacher account. Admin and
Bendahara can assign either type; Wali Kelas can assign students only to their own class and cannot
move students from another class. The endpoint does not create a class.

`GET classes/list.php` is public and returns only each class's `id`, `name`, and `academicYear`.
Listing a class does not assign it to a teacher account.

Teachers can set an Android password for students in their assigned class; Admin and Bendahara
can set passwords for any student. Passwords must be 8 to 72 bytes. Resetting a password revokes
that student's existing Android sessions. Android login uses the student's name and password;
include `nis` when duplicate names need disambiguation. Student access tokens expire after 30 days
and are stored as hashes.

There is no static API key. `POST auth/login.php` returns a 64-character bearer token that expires
after 30 days. Send it as `Authorization: Bearer <token>` to protected routes. The token is
account-specific and stored in the `tokens` table; do not put it in source control or share it as
a permanent application key.

## Configuration

XAMPP defaults to `127.0.0.1:3306`, database `kasmate`, user `root`, and a blank password.
Apache can override these with `KASMATE_DB_HOST`, `KASMATE_DB_PORT`, `KASMATE_DB_NAME`,
`KASMATE_DB_USER`, and `KASMATE_DB_PASSWORD`. Set `KASMATE_CORS_ORIGINS` to a comma-separated
list of exact web origins if a browser-based client needs cross-origin access. Native clients
do not need CORS.

Local website development origins `http://localhost` and `http://127.0.0.1` on ports `3000`,
`5173`, and `5500` are allowed by default. For other origins, set Apache's `KASMATE_CORS_ORIGINS` to a
comma-separated list of exact origins and restart Apache. When the website is hosted, add its
exact origin (scheme, host, and optional port, with no path) to that allowlist.

The desktop app defaults to `http://127.0.0.1/KasMateAPI/`; set Windows environment variable
`KASMATE_API_BASE_URL` to use another host, such as the XAMPP machine's LAN address.

Apply `ClassFinance/Database/007_api_tokens.sql` once if the `tokens` table does not yet exist.
Apply `ClassFinance/Database/009_android_student_auth.sql` once to enable student Android sign-in.
Apply `ClassFinance/Database/010_android_push_tokens.sql` once to store Android FCM device tokens.
Apply `ClassFinance/Database/011_android_fcm_installation_ids.sql` once to store Firebase installation IDs.
Apply `ClassFinance/Database/012_android_payment_requests.sql` once to enable student-submitted payments for desktop approval.
Apply `ClassFinance/Database/013_android_payment_proof_filename.sql` once to retain the original proof filename. Accepted proof files are JPG, PNG, WebP, and PDF.
Apply `ClassFinance/Database/014_transaction_proof.sql` once to store optional photos attached to desktop transactions.

## Android push notifications

Add the Firebase Android app for package `com.smktel.kasmate` and place its
`google-services.json` in the Android `app` directory. The Android build only applies the Google
Services plugin when that file exists; without it, authenticated API polling remains the fallback.

For XAMPP, configure Apache with `KASMATE_FIREBASE_PROJECT_ID` and
`KASMATE_FIREBASE_SERVICE_ACCOUNT`. The second value must point to a Firebase service-account JSON
file stored outside `htdocs`. Enable the Firebase Cloud Messaging API and grant that service
account permission to send FCM messages. Restart Apache after changing its environment. Desktop
notification rows are committed to MariaDB first, then sent to each registered Android device.
