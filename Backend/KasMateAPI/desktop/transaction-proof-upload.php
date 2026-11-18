<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../helpers/payment_proofs.php';
require_once __DIR__ . '/../middleware/auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to attach a transaction photo.');
}

$pdo = null;
$storedPath = null;
try {
    $pdo = getDb();
    $user = requireAuth($pdo);
    requireRole($user, ['admin', 'bendahara']);

    $transactionId = filter_var($_POST['transactionId'] ?? null, FILTER_VALIDATE_INT);
    if ($transactionId === false || $transactionId === null || $transactionId < 1) {
        sendResponse(400, null, 'A valid transaction ID is required.');
    }

    $upload = $_FILES['proof'] ?? null;
    if (!is_array($upload) || ($upload['error'] ?? UPLOAD_ERR_NO_FILE) !== UPLOAD_ERR_OK ||
        !isset($upload['tmp_name']) || !is_uploaded_file($upload['tmp_name'])) {
        sendResponse(400, null, 'Choose a photo to attach to this transaction.');
    }
    $size = (int) ($upload['size'] ?? 0);
    if ($size < 1 || $size > 10 * 1024 * 1024) {
        sendResponse(413, null, 'Transaction photos must be 10 MB or smaller.');
    }

    $mime = (new finfo(FILEINFO_MIME_TYPE))->file($upload['tmp_name']);
    $extension = match ($mime) {
        'image/jpeg' => 'jpg',
        'image/png' => 'png',
        'image/webp' => 'webp',
        default => null,
    };
    if ($extension === null) {
        sendResponse(415, null, 'Choose a JPG, PNG, or WebP photo.');
    }

    $transactionQuery = $pdo->prepare('SELECT id, proof_file FROM transaksi WHERE id = ? LIMIT 1');
    $transactionQuery->execute([(int) $transactionId]);
    $transaction = $transactionQuery->fetch();
    if (!$transaction) sendResponse(404, null, 'The transaction could not be found.');

    $directory = paymentProofDirectory();
    if (!is_dir($directory) && !mkdir($directory, 0700, true) && !is_dir($directory)) {
        throw new RuntimeException('The transaction photo folder could not be created.');
    }
    $fileName = 'transaction-' . (int) $transactionId . '-' . bin2hex(random_bytes(12)) . '.' . $extension;
    $storedPath = $directory . DIRECTORY_SEPARATOR . $fileName;
    if (!move_uploaded_file($upload['tmp_name'], $storedPath)) {
        throw new RuntimeException('The transaction photo could not be stored.');
    }

    $originalName = basename((string) ($upload['name'] ?? ''));
    $originalName = preg_replace('/[\x00-\x1F\x7F]/u', '', $originalName) ?? '';
    $originalName = function_exists('mb_substr')
        ? mb_substr($originalName, 0, 255, 'UTF-8')
        : substr($originalName, 0, 255);
    if ($originalName === '') $originalName = 'transaction-photo.' . $extension;

    $update = $pdo->prepare(
        'UPDATE transaksi SET proof_file = ?, proof_original_name = ? WHERE id = ?'
    );
    $update->execute([$fileName, $originalName, (int) $transactionId]);

    $previousFileName = is_string($transaction['proof_file']) ? $transaction['proof_file'] : '';
    if ($previousFileName !== '' && $previousFileName !== $fileName) {
        $previousPath = paymentProofPath($previousFileName);
        if ($previousPath !== null) @unlink($previousPath);
    }

    sendResponse(200, [
        'transactionId' => (int) $transactionId,
        'fileName' => $originalName,
    ]);
} catch (Throwable $exception) {
    if ($pdo instanceof PDO && $pdo->inTransaction()) $pdo->rollBack();
    if ($storedPath !== null && is_file($storedPath)) @unlink($storedPath);
    error_log('KasMate transaction photo upload failed: ' . $exception->getMessage());
    sendResponse(503, null, 'The transaction photo could not be uploaded.');
}
