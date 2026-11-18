<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to read student notifications.');
}

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    $statement = $pdo->prepare(
        'SELECT id, bill_id, title, message, is_read, created_at
         FROM notifications
         WHERE student_id = ?
         ORDER BY created_at DESC, id DESC'
    );
    $statement->execute([(int) $student['id']]);
    $notifications = array_map(static fn(array $row): array => [
        'id' => (int) $row['id'],
        'billId' => $row['bill_id'] === null ? null : (int) $row['bill_id'],
        'title' => $row['title'],
        'message' => $row['message'],
        'isRead' => (bool) $row['is_read'],
        'createdAt' => isoDateTime($row['created_at']),
    ], $statement->fetchAll());

    sendResponse(200, $notifications);
} catch (Throwable $exception) {
    error_log('KasMate Android notifications request failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Student notifications are temporarily unavailable.');
}
