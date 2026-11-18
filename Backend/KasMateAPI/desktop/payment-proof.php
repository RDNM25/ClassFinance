<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../helpers/payment_proofs.php';
require_once __DIR__ . '/../middleware/auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to view payment proof.');
}

try {
    $pdo = getDb();
    $user = requireAuth($pdo);
    $role = strtolower((string) ($user['role'] ?? ''));
    $isTreasurer = in_array($role, ['admin', 'bendahara'], true);
    $isTeacher = in_array($role, ['wali_kelas', 'walikelas'], true);
    if (!$isTreasurer && !$isTeacher) {
        sendResponse(403, null, 'This account cannot access payment proofs.');
    }

    $requestId = filter_var($_GET['id'] ?? null, FILTER_VALIDATE_INT);
    $transactionId = filter_var($_GET['transactionId'] ?? null, FILTER_VALIDATE_INT);
    $hasRequestId = $requestId !== false && $requestId !== null && $requestId > 0;
    $hasTransactionId = $transactionId !== false && $transactionId !== null && $transactionId > 0;
    if ($hasRequestId === $hasTransactionId) {
        sendResponse(400, null, 'Provide one valid payment request ID or transaction ID.');
    }

    if ($hasTransactionId) {
        $statement = $pdo->prepare(
            'SELECT COALESCE(t.proof_file, pr.proof_file) AS proof_file,
                    COALESCE(NULLIF(t.proof_original_name, \'\'), pr.proof_original_name) AS proof_original_name,
                    t.class_id AS transaction_class_id, b.class_id AS bill_class_id
             FROM transaksi t
             LEFT JOIN android_payment_requests pr ON pr.transaction_id = t.id
             LEFT JOIN bill_students bs ON bs.id = pr.bill_student_id
             LEFT JOIN bills b ON b.id = bs.bill_id
             WHERE t.id = ? LIMIT 1'
        );
        $statement->execute([(int) $transactionId]);
    } else {
        $statement = $pdo->prepare(
            'SELECT pr.id, pr.proof_file, pr.proof_original_name, b.class_id AS bill_class_id
             FROM android_payment_requests pr
             JOIN bill_students bs ON bs.id = pr.bill_student_id
             JOIN bills b ON b.id = bs.bill_id
             WHERE pr.id = ? LIMIT 1'
        );
        $statement->execute([(int) $requestId]);
    }
    $proof = $statement->fetch();
    if (!$proof) sendResponse(404, null, 'No payment proof is available for this transaction.');

    $proofClassId = (int) ($proof['transaction_class_id'] ?? $proof['bill_class_id'] ?? 0);
    if ($isTeacher && (int) ($user['class_id'] ?? 0) !== $proofClassId) {
        sendResponse(403, null, 'This account cannot access payment proofs for another class.');
    }

    $fileName = $proof['proof_file'];
    $path = is_string($fileName) ? paymentProofPath($fileName) : null;
    if ($path === null) sendResponse(404, null, 'No payment proof is available for this request.');

    $mime = (new finfo(FILEINFO_MIME_TYPE))->file($path);
    if (!in_array($mime, ['image/jpeg', 'image/png', 'image/webp', 'application/pdf'], true)) {
        sendResponse(415, null, 'The stored payment proof is not a supported file.');
    }
    header_remove('Content-Type');
    header('Content-Type: ' . $mime);
    header('Content-Length: ' . (string) filesize($path));
    $extension = $mime === 'application/pdf'
        ? 'pdf'
        : ($mime === 'image/jpeg' ? 'jpg' : ($mime === 'image/png' ? 'png' : 'webp'));
    $downloadId = $hasTransactionId ? (int) $transactionId : (int) $requestId;
    header('Content-Disposition: inline; filename="payment-proof-' . $downloadId . '.' . $extension . '"');
    header('Cache-Control: private, no-store');
    header('X-Content-Type-Options: nosniff');
    readfile($path);
    exit;
} catch (Throwable $exception) {
    error_log('KasMate desktop payment proof failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Payment proof is temporarily unavailable.');
}
