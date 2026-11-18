<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../helpers/payment_proofs.php';
require_once __DIR__ . '/../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to submit a payment request.');
}

$proofStorageName = null;
$proofOriginalName = null;
$proofPath = null;
$pdo = null;

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    $billStudentId = filter_var($_POST['billStudentId'] ?? null, FILTER_VALIDATE_INT);
    $method = strtoupper(trim((string) ($_POST['paymentMethod'] ?? '')));
    if (!$billStudentId || $billStudentId < 1) {
        sendResponse(400, null, 'Select a valid bill.');
    }
    if (!in_array($method, ['QRIS', 'TF', 'TUNAI'], true)) {
        sendResponse(400, null, 'Choose QRIS, transfer, or cash as the payment method.');
    }

    $file = $_FILES['proof'] ?? null;
    if (!is_array($file) || (int) ($file['error'] ?? UPLOAD_ERR_NO_FILE) === UPLOAD_ERR_NO_FILE) {
        sendResponse(400, null, 'Attach a payment proof file before sending the request.');
    }
    if ((int) ($file['error'] ?? UPLOAD_ERR_OK) !== UPLOAD_ERR_OK || !is_uploaded_file((string) ($file['tmp_name'] ?? ''))) {
        sendResponse(400, null, 'The payment proof could not be uploaded.');
    }
    if ((int) ($file['size'] ?? 0) < 1 || (int) $file['size'] > 5 * 1024 * 1024) {
        sendResponse(413, null, 'Payment proof must be smaller than 5 MB.');
    }
    $mime = (new finfo(FILEINFO_MIME_TYPE))->file((string) $file['tmp_name']);
    $extensions = [
        'image/jpeg' => 'jpg',
        'image/png' => 'png',
        'image/webp' => 'webp',
        'application/pdf' => 'pdf',
    ];
    if (!isset($extensions[$mime])) {
        sendResponse(415, null, 'Attach a JPG, PNG, WebP, or PDF proof.');
    }
    $submittedName = trim((string) ($_POST['proofFileName'] ?? $file['name'] ?? ''));
    $submittedName = basename(str_replace('\\', '/', $submittedName));
    $submittedName = trim(preg_replace('/[\x00-\x1F\x7F]/', '', $submittedName) ?? '');
    $proofOriginalName = $submittedName !== '' ? $submittedName : 'payment-proof.' . $extensions[$mime];
    $proofOriginalName = function_exists('mb_substr')
        ? mb_substr($proofOriginalName, 0, 255, 'UTF-8')
        : substr($proofOriginalName, 0, 255);
    $proofDirectory = paymentProofDirectory();
    if (!is_dir($proofDirectory) && !mkdir($proofDirectory, 0700, true) && !is_dir($proofDirectory)) {
        throw new RuntimeException('Payment proof storage could not be created.');
    }
    $proofStorageName = bin2hex(random_bytes(20)) . '.' . $extensions[$mime];
    $proofPath = $proofDirectory . DIRECTORY_SEPARATOR . $proofStorageName;
    if (!move_uploaded_file((string) $file['tmp_name'], $proofPath)) {
        throw new RuntimeException('Payment proof could not be stored.');
    }

    $pdo->beginTransaction();
    $billStatement = $pdo->prepare(
        'SELECT bs.id, bs.student_id
         FROM bill_students bs
         WHERE bs.id = ? AND bs.student_id = ?
         FOR UPDATE'
    );
    $billStatement->execute([(int) $billStudentId, (int) $student['id']]);
    if (!$billStatement->fetch()) {
        $pdo->rollBack();
        if ($proofPath !== null) @unlink($proofPath);
        sendResponse(404, null, 'This bill was not found for your account.');
    }

    $balanceStatement = $pdo->prepare('SELECT amount_due FROM bill_student_balances WHERE id = ?');
    $balanceStatement->execute([(int) $billStudentId]);
    $amountDue = (int) $balanceStatement->fetchColumn();
    if ($amountDue < 1) {
        $pdo->rollBack();
        if ($proofPath !== null) @unlink($proofPath);
        sendResponse(409, null, 'This bill has already been paid.');
    }

    $pendingStatement = $pdo->prepare(
        "SELECT id FROM android_payment_requests
         WHERE bill_student_id = ? AND status = 'PENDING'
         LIMIT 1 FOR UPDATE"
    );
    $pendingStatement->execute([(int) $billStudentId]);
    if ($pendingStatement->fetch()) {
        $pdo->rollBack();
        if ($proofPath !== null) @unlink($proofPath);
        sendResponse(409, null, 'A payment request for this bill is already awaiting review.');
    }

    $insert = $pdo->prepare(
        "INSERT INTO android_payment_requests
            (bill_student_id, student_id, requested_amount, payment_method, proof_file, proof_original_name)
         VALUES (?, ?, ?, ?, ?, ?)"
    );
    $insert->execute([
        (int) $billStudentId,
        (int) $student['id'],
        $amountDue,
        $method,
        $proofStorageName,
        $proofOriginalName,
    ]);
    $requestId = (int) $pdo->lastInsertId();
    $pdo->commit();

    sendResponse(201, [
        'id' => $requestId,
        'billStudentId' => (int) $billStudentId,
        'amount' => $amountDue,
        'method' => $method,
        'status' => 'PENDING',
        'proofAttached' => $proofStorageName !== null,
        'proofFileName' => $proofOriginalName,
    ]);
} catch (Throwable $exception) {
    if ($pdo instanceof PDO && $pdo->inTransaction()) $pdo->rollBack();
    if ($proofPath !== null && is_file($proofPath)) @unlink($proofPath);
    error_log('KasMate Android payment submission failed: ' . $exception->getMessage());
    sendResponse(500, null, 'The payment request could not be submitted. Please try again.');
}
