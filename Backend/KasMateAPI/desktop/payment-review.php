<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../helpers/fcm.php';
require_once __DIR__ . '/../middleware/auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to review a payment request.');
}

$pdo = null;
$studentNotification = null;
try {
    $pdo = getDb();
    $user = requireAuth($pdo);
    requireRole($user, ['admin', 'bendahara']);
    $input = readJsonInput();
    $requestId = filter_var($input['requestId'] ?? null, FILTER_VALIDATE_INT);
    $decision = strtolower(trim((string) ($input['decision'] ?? '')));
    $reviewNote = trim((string) ($input['reviewNote'] ?? ''));
    if (!$requestId || $requestId < 1 || !in_array($decision, ['approve', 'reject'], true)) {
        sendResponse(400, null, 'Choose a valid request and review action.');
    }

    $pdo->beginTransaction();
    $billLookup = $pdo->prepare('SELECT bill_student_id FROM android_payment_requests WHERE id = ?');
    $billLookup->execute([(int) $requestId]);
    $billStudentId = (int) $billLookup->fetchColumn();
    if ($billStudentId < 1) {
        $pdo->rollBack();
        sendResponse(404, null, 'Payment request not found.');
    }

    // Match the mobile submit lock order so simultaneous submissions/reviews cannot deadlock.
    $billLock = $pdo->prepare('SELECT id FROM bill_students WHERE id = ? FOR UPDATE');
    $billLock->execute([$billStudentId]);
    if (!$billLock->fetchColumn()) {
        $pdo->rollBack();
        sendResponse(404, null, 'The bill for this payment request no longer exists.');
    }

    $statement = $pdo->prepare(
        'SELECT pr.id, pr.bill_student_id, pr.student_id, pr.requested_amount,
                pr.payment_method, pr.status, s.nama, b.id AS bill_id, b.name AS bill_name,
                b.class_id
         FROM android_payment_requests pr
         JOIN bill_students bs ON bs.id = pr.bill_student_id
         JOIN bills b ON b.id = bs.bill_id
         JOIN students s ON s.id = pr.student_id
         WHERE pr.id = ? AND pr.bill_student_id = ?
         FOR UPDATE'
    );
    $statement->execute([(int) $requestId, $billStudentId]);
    $request = $statement->fetch();
    if (!$request) {
        $pdo->rollBack();
        sendResponse(404, null, 'Payment request not found.');
    }
    if ($request['status'] !== 'PENDING') {
        $pdo->rollBack();
        sendResponse(409, null, 'This payment request has already been reviewed.');
    }

    $transactionId = null;
    if ($decision === 'approve') {
        $billStatement = $pdo->prepare('SELECT assessed_amount, amount_due FROM bill_students WHERE id = ? FOR UPDATE');
        $billStatement->execute([(int) $request['bill_student_id']]);
        $billBalance = $billStatement->fetch();
        $paymentStatement = $pdo->prepare(
            "SELECT amount FROM transaksi
             WHERE bill_student_id = ? AND type = 'MASUK' AND is_refund = 0
             FOR UPDATE"
        );
        $paymentStatement->execute([(int) $request['bill_student_id']]);
        $payments = $paymentStatement->fetchAll(PDO::FETCH_COLUMN);
        $paymentCount = count($payments);
        $paidTotal = array_sum(array_map('intval', $payments));
        $amountDue = $paymentCount > 0
            ? max(0, (int) $billBalance['assessed_amount'] - $paidTotal)
            : (int) $billBalance['amount_due'];
        $requestedAmount = (int) $request['requested_amount'];
        if ($amountDue < 1 || $requestedAmount !== $amountDue) {
            $reviewNote = 'Saldo tagihan berubah sejak permintaan dibuat. Ajukan kembali pembayaran dengan nominal terbaru.';
            $staleUpdate = $pdo->prepare(
                "UPDATE android_payment_requests
                 SET status = 'REJECTED', review_note = ?, reviewed_by = ?, reviewed_at = NOW()
                 WHERE id = ? AND status = 'PENDING'"
            );
            $staleUpdate->execute([$reviewNote, (int) $user['id'], (int) $requestId]);
            if ($staleUpdate->rowCount() !== 1) {
                $pdo->rollBack();
                sendResponse(409, null, 'This payment request was reviewed by another admin.');
            }

            $notificationInsert = $pdo->prepare(
                'INSERT INTO notifications (student_id, bill_id, title, message, is_read, created_at)
                 VALUES (?, ?, ?, ?, 0, NOW())'
            );
            $notificationInsert->execute([
                (int) $request['student_id'],
                (int) $request['bill_id'],
                'Permintaan pembayaran perlu diajukan ulang',
                $reviewNote,
            ]);
            $studentNotification = [
                'id' => (int) $pdo->lastInsertId(),
                'studentId' => (int) $request['student_id'],
                'title' => 'Permintaan pembayaran perlu diajukan ulang',
                'message' => $reviewNote,
            ];
            $pdo->commit();
            sendStudentPushNotifications($pdo, [$studentNotification]);
            sendResponse(409, null, 'The bill balance changed. The old request was closed; ask the student to submit again.');
        }

        $reviewerName = trim((string) ($user['name'] ?? '')) ?: (string) ($user['username'] ?? 'Admin');
        $insertTransaction = $pdo->prepare(
            "INSERT INTO transaksi
                (class_id, type, payment_method, amount, note, student_id, bill_student_id,
                 created_by, created_at, affects_kas, is_refund, is_pending_refund)
             VALUES (?, 'MASUK', ?, ?, ?, ?, ?, ?, NOW(), 1, 0, 0)"
        );
        $insertTransaction->execute([
            (int) $request['class_id'],
            (string) $request['payment_method'],
            $requestedAmount,
            'Pembayaran Android · ' . $request['nama'] . ' · ' . $request['bill_name'],
            (int) $request['student_id'],
            (int) $request['bill_student_id'],
            $reviewerName,
        ]);
        $transactionId = (int) $pdo->lastInsertId();
        $status = 'APPROVED';
        $title = 'Pembayaran disetujui';
        $message = 'Pembayaran untuk ' . $request['bill_name'] . ' telah disetujui admin.';
        $reviewNote = $reviewNote !== '' ? $reviewNote : 'Pembayaran disetujui.';
    } else {
        $status = 'REJECTED';
        $title = 'Pembayaran perlu diperbaiki';
        $message = $reviewNote !== ''
            ? $reviewNote
            : 'Permintaan pembayaran untuk ' . $request['bill_name'] . ' ditolak. Periksa metode atau bukti lalu ajukan kembali.';
        $reviewNote = $message;
    }

    $reviewNote = function_exists('mb_substr')
        ? mb_substr($reviewNote, 0, 500, 'UTF-8')
        : substr($reviewNote, 0, 500);

    $update = $pdo->prepare(
        'UPDATE android_payment_requests
         SET status = ?, review_note = ?, transaction_id = ?, reviewed_by = ?, reviewed_at = NOW()
         WHERE id = ? AND status = \'PENDING\''
    );
    $update->execute([$status, $reviewNote, $transactionId, (int) $user['id'], (int) $requestId]);
    if ($update->rowCount() !== 1) {
        $pdo->rollBack();
        sendResponse(409, null, 'This payment request was reviewed by another admin.');
    }

    $notificationInsert = $pdo->prepare(
        'INSERT INTO notifications (student_id, bill_id, title, message, is_read, created_at)
         VALUES (?, ?, ?, ?, 0, NOW())'
    );
    $notificationInsert->execute([(int) $request['student_id'], (int) $request['bill_id'], $title, $message]);
    $studentNotification = [
        'id' => (int) $pdo->lastInsertId(),
        'studentId' => (int) $request['student_id'],
        'title' => $title,
        'message' => $message,
    ];
    $pdo->commit();

    sendStudentPushNotifications($pdo, [$studentNotification]);
    sendResponse(200, [
        'requestId' => (int) $requestId,
        'status' => $status,
        'transactionId' => $transactionId,
    ]);
} catch (Throwable $exception) {
    if ($pdo instanceof PDO && $pdo->inTransaction()) $pdo->rollBack();
    error_log('KasMate desktop payment review failed: ' . $exception->getMessage());
    sendResponse(500, null, 'The payment request could not be reviewed.');
}
