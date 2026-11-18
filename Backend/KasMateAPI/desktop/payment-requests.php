<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to read pending payment requests.');
}

try {
    $pdo = getDb();
    $user = requireAuth($pdo);
    requireRole($user, ['admin', 'bendahara']);
    $statement = $pdo->query(
        "SELECT pr.id, pr.bill_student_id AS billStudentId, pr.student_id AS studentId,
                pr.requested_amount AS amount, pr.payment_method AS method,
                pr.proof_file IS NOT NULL AS proofAvailable,
                pr.proof_original_name AS proofFileName, pr.proof_file AS proofStorageName,
                pr.created_at AS createdAt,
                s.nama AS studentName, s.nis AS studentNis, c.name AS className,
                b.name AS billName
         FROM android_payment_requests pr
         JOIN students s ON s.id = pr.student_id
         JOIN bill_students bs ON bs.id = pr.bill_student_id
         JOIN bills b ON b.id = bs.bill_id
         LEFT JOIN classes c ON c.id = b.class_id
         WHERE pr.status = 'PENDING'
         ORDER BY pr.created_at ASC, pr.id ASC"
    );
    $requests = array_map(static function (array $row): array {
        $proofFileName = trim((string) ($row['proofFileName'] ?? ''));
        if ($proofFileName === '' && !empty($row['proofStorageName'])) {
            $extension = strtolower((string) pathinfo($row['proofStorageName'], PATHINFO_EXTENSION));
            $proofFileName = $extension !== '' ? 'payment-proof.' . $extension : '';
        }
        return [
        'id' => (int) $row['id'],
        'billStudentId' => (int) $row['billStudentId'],
        'studentId' => (int) $row['studentId'],
        'studentName' => $row['studentName'],
        'studentNis' => $row['studentNis'],
        'className' => $row['className'],
        'billName' => $row['billName'],
        'amount' => (int) $row['amount'],
        'method' => $row['method'],
        'proofAvailable' => (bool) $row['proofAvailable'],
        'proofFileName' => $proofFileName,
        'createdAt' => isoDateTime($row['createdAt']),
        ];
    }, $statement->fetchAll());

    sendResponse(200, $requests);
} catch (Throwable $exception) {
    error_log('KasMate desktop payment requests failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Pending payment requests are temporarily unavailable.');
}
