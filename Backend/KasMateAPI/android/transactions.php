<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to read student transactions.');
}

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    $statement = $pdo->prepare(
        'SELECT id, type, payment_method, amount, note, created_at, bill_student_id,
                affects_kas, is_refund
         FROM transaksi
         WHERE student_id = ?
         ORDER BY created_at DESC, id DESC'
    );
    $statement->execute([(int) $student['id']]);
    $transactions = array_map(static fn(array $row): array => [
        'id' => (int) $row['id'],
        'type' => $row['type'],
        'paymentMethod' => $row['payment_method'],
        'amount' => $row['amount'],
        'note' => $row['note'],
        'createdAt' => isoDateTime($row['created_at']),
        'billStudentId' => $row['bill_student_id'] === null ? null : (int) $row['bill_student_id'],
        'affectsKas' => (bool) $row['affects_kas'],
        'isRefund' => (bool) $row['is_refund'],
    ], $statement->fetchAll());

    sendResponse(200, $transactions);
} catch (Throwable $exception) {
    error_log('KasMate Android transactions request failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Student transactions are temporarily unavailable.');
}
