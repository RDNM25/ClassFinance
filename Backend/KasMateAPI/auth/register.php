<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'POST') {
    header('Allow: POST, OPTIONS');
    sendResponse(405, null, 'Use POST to create a teacher account.');
}

$input = readJsonInput();
$name = trim((string) ($input['name'] ?? $input['nama'] ?? ''));
$username = trim((string) ($input['username'] ?? ''));
$password = (string) ($input['password'] ?? '');
$className = trim((string) ($input['className'] ?? ''));
$academicYear = trim((string) ($input['academicYear'] ?? ''));
$textLength = static fn(string $value): int => function_exists('mb_strlen') ? mb_strlen($value, 'UTF-8') : strlen($value);

if ($name === '' || $textLength($name) > 255) {
    sendResponse(400, null, 'Name is required and must be at most 255 characters.');
}
if ($textLength($username) < 3 || $textLength($username) > 100) {
    sendResponse(400, null, 'Username must be between 3 and 100 characters.');
}
if (strlen($password) < 8 || strlen($password) > 72) {
    sendResponse(400, null, 'Password must be between 8 and 72 bytes long.');
}

$hasClassName = $className !== '';
$hasAcademicYear = $academicYear !== '';
if ($hasClassName !== $hasAcademicYear) {
    sendResponse(400, null, 'Provide both className and academicYear to register a class.');
}
if ($hasClassName && ($textLength($className) > 150 || $textLength($academicYear) > 20)) {
    sendResponse(400, null, 'Class name must be at most 150 characters and academic year at most 20.');
}

try {
    $pdo = getDb();
    $existing = $pdo->prepare('SELECT id FROM users WHERE username = ? LIMIT 1');
    $existing->execute([$username]);
    if ($existing->fetchColumn() !== false) {
        sendResponse(409, null, 'That username is already in use.');
    }

    $pdo->beginTransaction();
    $classId = null;
    if ($hasClassName) {
        $classStatement = $pdo->prepare('INSERT INTO classes (name, academic_year) VALUES (?, ?)');
        $classStatement->execute([$className, $academicYear]);
        $classId = (int) $pdo->lastInsertId();
    }

    $statement = $pdo->prepare(
        'INSERT INTO users (name, username, password_hash, role, class_id) VALUES (?, ?, ?, ?, ?)'
    );
    $statement->execute([$name, $username, password_hash($password, PASSWORD_DEFAULT), 'wali_kelas', $classId]);
    $userId = (int) $pdo->lastInsertId();
    $pdo->commit();

    sendResponse(201, [
        'id' => $userId,
        'name' => $name,
        'username' => $username,
        'role' => 'wali_kelas',
        'classId' => $classId,
    ]);
} catch (PDOException $exception) {
    if (isset($pdo) && $pdo instanceof PDO && $pdo->inTransaction()) {
        $pdo->rollBack();
    }
    if (($exception->errorInfo[1] ?? null) === 1062) {
        sendResponse(409, null, 'That username is already in use.');
    }
    error_log('KasMate API teacher registration database error: ' . $exception->getMessage());
    sendResponse(503, null, 'Teacher registration is temporarily unavailable.');
} catch (Throwable $exception) {
    if (isset($pdo) && $pdo instanceof PDO && $pdo->inTransaction()) {
        $pdo->rollBack();
    }
    error_log('KasMate API teacher registration failed: ' . $exception->getMessage());
    sendResponse(500, null, 'Teacher registration could not be completed.');
}
