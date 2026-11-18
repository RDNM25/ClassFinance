<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to read student bills.');
}

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    $statement = $pdo->prepare(
        'SELECT bsb.id AS billStudentId, b.id AS billId, b.name, b.amount,
                b.created_at, b.weekly_schedule_id, b.period_start, b.period_end,
                b.is_archived, bsb.status, bsb.amount_due, bsb.amount_paid,
                bsb.assessed_amount
         FROM bill_student_balances bsb
         JOIN bills b ON b.id = bsb.bill_id
         WHERE bsb.student_id = ?
         ORDER BY COALESCE(b.period_start, DATE(b.created_at)) DESC, b.id DESC'
    );
    $statement->execute([(int) $student['id']]);
    $bills = array_map(static fn(array $row): array => [
        'billStudentId' => (int) $row['billStudentId'],
        'billId' => (int) $row['billId'],
        'name' => $row['name'],
        'type' => $row['weekly_schedule_id'] === null ? 'iuran' : 'mingguan',
        'amount' => $row['amount'],
        'amountDue' => $row['amount_due'],
        'amountPaid' => $row['amount_paid'],
        'assessedAmount' => $row['assessed_amount'],
        'status' => $row['status'],
        'createdAt' => isoDateTime($row['created_at']),
        'periodStart' => $row['period_start'],
        'periodEnd' => $row['period_end'],
        'isArchived' => (bool) $row['is_archived'],
    ], $statement->fetchAll());

    sendResponse(200, $bills);
} catch (Throwable $exception) {
    error_log('KasMate Android bills request failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Student bills are temporarily unavailable.');
}
