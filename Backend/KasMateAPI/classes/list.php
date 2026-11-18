<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to list classes.');
}

try {
    $pdo = getDb();
    $statement = $pdo->query(
        'SELECT id, name, school_name, academic_year FROM classes ORDER BY academic_year DESC, name ASC, id ASC'
    );
    $classes = array_map(static fn(array $row): array => [
        'id' => (int) $row['id'],
        'name' => $row['name'],
        'schoolName' => $row['school_name'],
        'academicYear' => $row['academic_year'],
    ], $statement->fetchAll());

    sendResponse(200, $classes);
} catch (Throwable $exception) {
    error_log('KasMate API class list failed: ' . $exception->getMessage());
    sendResponse(503, null, 'The class list is temporarily unavailable.');
}
