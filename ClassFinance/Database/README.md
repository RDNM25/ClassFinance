# KasMate database and API

The desktop app communicates with MariaDB through the PHP API in `Backend/KasMateAPI`.
It no longer connects to MariaDB directly or stores database credentials.

## Run locally with XAMPP

1. Start **Apache** and **MySQL** in the XAMPP Control Panel.
2. Keep the API deployed at `D:\xampp\htdocs\KasMateAPI` (the source is in `Backend/KasMateAPI`).
3. In phpMyAdmin, import the numbered SQL files into the existing `kasmate` database. Migration
   `007_api_tokens.sql` adds the staff bearer-token table required for API sign-in. Migration
   `008_promote_single_account_to_admin.sql` promotes the sole existing login account to Admin.
   Migration `009_android_student_auth.sql` adds teacher-managed Android passwords and student sessions.
   Migration `010_android_push_tokens.sql` adds per-device Firebase push registrations.
   Migration `011_android_fcm_installation_ids.sql` updates those registrations to Firebase installation IDs.
   Migration `012_android_payment_requests.sql` adds student payment requests awaiting desktop approval.
   Migration `013_android_payment_proof_filename.sql` stores the original attached proof filename for student and desktop review.
   Migration `014_transaction_proof.sql` stores optional photos attached to desktop transactions.
   Migration `015_add_class_school_name.sql` stores the school name entered when a class is registered on the web.
4. Start Class Finance. The default API URL is `http://127.0.0.1/KasMateAPI/`.

If XAMPP or the database uses custom settings, configure the PHP environment variables
`KASMATE_DB_HOST`, `KASMATE_DB_PORT`, `KASMATE_DB_NAME`, `KASMATE_DB_USER`, and
`KASMATE_DB_PASSWORD` for Apache. The defaults are `127.0.0.1:3306`, database `kasmate`,
user `root`, and a blank password. To change the API address, set the Windows environment
variable `KASMATE_API_BASE_URL`, including the final slash (for example,
`http://192.168.1.20/KasMateAPI/` for a device on the same network).

## Data model

The API reads and writes students, classes, weekly schedules, weekly bills, per-student bill
balances, transactions, and notifications. Weekly occurrences are stored in `bills` with
`weekly_schedule_id`, `period_start`, and `period_end`; each student's entry is in
`bill_students`, and payments link through `transaksi.bill_student_id`. The API reads computed
amounts from the `bill_student_balances` view. Payment methods are `TUNAI`, `QRIS`, and `TF`.

Staff login is verified by PHP against the existing bcrypt `password_hash`. Student Android login
uses each student's name and a password set by a teacher. Password hashes remain server-side, and
student tokens only grant access to that student's own data. Admin and Bendahara accounts can see and
manage all classes; Wali Kelas data is limited to the assigned class. The desktop Admin account
starts on a class overview and uses a selected class as the scope for its dashboard and data pages.

Migrations `004_bill_student_ledger.sql`, `005_weekly_only_billing.sql`, and
`006_transaction_payment_method.sql` add weekly balance tracking, archive old one-off bills,
and add transaction payment methods. `007_api_tokens.sql` adds API sessions. Existing legacy
`payments` rows are not modified.

To deliver Android alerts while the app is closed, configure Firebase Cloud Messaging for the
Android package and set `KASMATE_FIREBASE_PROJECT_ID` and `KASMATE_FIREBASE_SERVICE_ACCOUNT` for
Apache. Keep the service-account JSON outside the web root and do not commit it.

Android payment requests do not affect a bill or class cash until Admin/Bendahara approves them in
the desktop app. Proof files are kept outside `htdocs` under `D:\xampp\private\payment-proofs` by
default. Set Apache's `KASMATE_PAYMENT_PROOF_DIR` variable to override this location.
