<?php
require_once __DIR__ . '/../config/database.php';
require_once __DIR__ . '/../helpers/response.php';
require_once __DIR__ . '/../middleware/student_auth.php';

if (($_SERVER['REQUEST_METHOD'] ?? '') !== 'GET') {
    header('Allow: GET, OPTIONS');
    sendResponse(405, null, 'Use GET to read the student profile.');
}

try {
    $student = requireStudentAuth(getDb());
    sendResponse(200, [
        'id' => (int) $student['id'],
        'name' => $student['nama'],
        'nis' => $student['nis'],
        'classId' => $student['class_id'] === null ? null : (int) $student['class_id'],
        'className' => $student['class_name'],
        'academicYear' => $student['academic_year'],
        'savingsBalance' => (int) $student['saldo_titipan'],
    ]);
} catch (Throwable $exception) {
    error_log('KasMate Android profile request failed: ' . $exception->getMessage());
    sendResponse(503, null, 'Student profile is temporarily unavailable.');
}
