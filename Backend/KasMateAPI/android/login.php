<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to sign in.');
}

$input = readJsonInput();
$name = trim((string) ($input['name'] ?? ''));
$nis = trim((string) ($input['nis'] ?? ''));
$password = (string) ($input['password'] ?? '');
if ($name === '' || $password === '') {
    sendResponse(400, null, 'Name and password are required.');
}

try {
    $pdo = getDb();
    $sql = 'SELECT id, nama, nis, class_id, saldo_titipan, android_password_hash
            FROM students WHERE nama = ?';
    $parameters = [$name];
    if ($nis !== '') {
        $sql .= ' AND nis = ?';
        $parameters[] = $nis;
    }
    $sql .= ' ORDER BY id LIMIT 2';
    $statement = $pdo->prepare($sql);
    $statement->execute($parameters);
    $matches = $statement->fetchAll();

    if (count($matches) > 1) {
        sendResponse(409, null, 'More than one student has this name. Include the NIS to sign in.');
    }
    $student = $matches[0] ?? null;
    if (!$student || $student['android_password_hash'] === null) {
        sendResponse(401, null, 'Name or password is incorrect, or Android access has not been set up.');
    }
    if (!password_verify($password, (string) $student['android_password_hash'])) {
        sendResponse(401, null, 'Name or password is incorrect.');
    }

    $token = bin2hex(random_bytes(32));
    $expiresAt = date('Y-m-d H:i:s', strtotime('+30 days'));
    $pdo->beginTransaction();
    $pdo->prepare('DELETE FROM student_tokens WHERE student_id = ? AND expires_at < NOW()')
        ->execute([(int) $student['id']]);
    $pdo->prepare(
        'INSERT INTO student_tokens (student_id, token_hash, expires_at) VALUES (?, ?, ?)'
    )->execute([(int) $student['id'], hash('sha256', $token), $expiresAt]);
    $pdo->commit();

    $classStatement = $pdo->prepare(
        'SELECT name, academic_year FROM classes WHERE id = ? LIMIT 1'
    );
    $classStatement->execute([$student['class_id']]);
    $class = $classStatement->fetch() ?: null;

    sendResponse(200, [
        'token' => $token,
        'expiresAt' => date(DATE_ATOM, strtotime($expiresAt)),
        'student' => [
            'id' => (int) $student['id'],
            'name' => $student['nama'],
            'nis' => $student['nis'],
            'classId' => $student['class_id'] === null ? null : (int) $student['class_id'],
            'className' => $class['name'] ?? null,
            'academicYear' => $class['academic_year'] ?? null,
            'savingsBalance' => (int) $student['saldo_titipan'],
        ],
    ]);
} catch (Throwable $exception) {
    if (isset($pdo) && $pdo instanceof PDO && $pdo->inTransaction()) {
        $pdo->rollBack();
    }
    error_log('KasMate Android login failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Student sign-in is temporarily unavailable.');
}
