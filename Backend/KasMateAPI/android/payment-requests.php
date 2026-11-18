<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to read payment requests.');
}

try {
    $pdo = getDb();
    $student = requireStudentAuth($pdo);
    $statement = $pdo->prepare(
        'SELECT pr.id, pr.bill_student_id AS billStudentId, pr.requested_amount AS amount,
                pr.payment_method AS method, pr.status, pr.review_note AS reviewNote,
                pr.proof_file IS NOT NULL AS proofAttached,
                pr.proof_original_name AS proofFileName, pr.proof_file AS proofStorageName,
                pr.created_at AS createdAt,
                b.name AS billName
         FROM android_payment_requests pr
         JOIN bill_students bs ON bs.id = pr.bill_student_id
         JOIN bills b ON b.id = bs.bill_id
         WHERE pr.student_id = ?
         ORDER BY pr.created_at DESC, pr.id DESC
         LIMIT 50'
    );
    $statement->execute([(int) $student['id']]);
    $requests = array_map(static function (array $row): array {
        $proofFileName = trim((string) ($row['proofFileName'] ?? ''));
        if ($proofFileName === '' && !empty($row['proofStorageName'])) {
            $extension = strtolower((string) pathinfo($row['proofStorageName'], PATHINFO_EXTENSION));
            $proofFileName = $extension !== '' ? 'payment-proof.' . $extension : '';
        }
        return [
        'id' => (int) $row['id'],
        'billStudentId' => (int) $row['billStudentId'],
        'billName' => $row['billName'],
        'amount' => (int) $row['amount'],
        'method' => $row['method'],
        'status' => $row['status'],
        'reviewNote' => $row['reviewNote'],
        'proofAttached' => (bool) $row['proofAttached'],
        'proofFileName' => $proofFileName,
        'createdAt' => isoDateTime($row['createdAt']),
        ];
    }, $statement->fetchAll());

    sendResponse(200, $requests);
} catch (Throwable $exception) {
    error_log('KasMate Android payment requests failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Payment requests are temporarily unavailable.');
}
