<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to read the class summary.');
}

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    $classId = isset($student['class_id']) ? (int) $student['class_id'] : 0;
    if ($classId < 1) {
        sendResponse(409, null, 'This student account is not assigned to a class yet.');
    }

    $balanceStatement = $pdo->prepare(
        "SELECT COALESCE(SUM(CASE WHEN UPPER(t.type) = 'MASUK' THEN t.amount ELSE 0 END), 0) AS income,
                COALESCE(SUM(CASE WHEN UPPER(t.type) = 'KELUAR' THEN t.amount ELSE 0 END), 0) AS expenses,
                COALESCE(SUM(CASE WHEN UPPER(t.type) = 'MASUK' THEN t.amount ELSE -t.amount END), 0) AS balance
         FROM transaksi t
         LEFT JOIN students s ON s.id = t.student_id
         WHERE COALESCE(t.class_id, s.class_id) = ? AND t.affects_kas = 1"
    );
    $balanceStatement->execute([$classId]);
    $balance = $balanceStatement->fetch();

    $iuranStatement = $pdo->prepare(
        'SELECT COALESCE(SUM(bsb.amount_paid), 0) AS collected,
                COALESCE(SUM(bsb.assessed_amount), 0) AS target
         FROM bill_student_balances bsb
         JOIN bills b ON b.id = bsb.bill_id
         WHERE b.class_id = ?
           AND b.weekly_schedule_id IS NULL
           AND b.period_start IS NULL
           AND b.period_end IS NULL'
    );
    $iuranStatement->execute([$classId]);
    $iuranTotals = $iuranStatement->fetch();

    $expenseStatement = $pdo->prepare(
        "SELECT t.id, t.note, t.amount, t.created_by, t.created_at
         FROM transaksi t
         LEFT JOIN students s ON s.id = t.student_id
         WHERE COALESCE(t.class_id, s.class_id) = ?
           AND UPPER(t.type) = 'KELUAR'
           AND t.affects_kas = 1
         ORDER BY t.created_at DESC, t.id DESC"
    );
    $expenseStatement->execute([$classId]);
    $expenses = array_map(static fn(array $row): array => [
        'id' => (int) $row['id'],
        'description' => $row['note'] ?? '',
        'amount' => (int) $row['amount'],
        'createdBy' => $row['created_by'] ?? '',
        'createdAt' => isoDateTime($row['created_at']),
    ], $expenseStatement->fetchAll());

    sendResponse(200, [
        'classBalance' => (int) $balance['balance'],
        'classIncome' => (int) $balance['income'],
        'classExpensesTotal' => (int) $balance['expenses'],
        'classIuranCollected' => (int) $iuranTotals['collected'],
        'classIuranTarget' => (int) $iuranTotals['target'],
        'expenses' => $expenses,
    ]);
} catch (Throwable $exception) {
    error_log('KasMate Android summary request failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Class finance data is temporarily unavailable.');
}
