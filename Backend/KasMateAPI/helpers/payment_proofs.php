<?php
function paymentProofDirectory(): string
{
    $configured = trim((string) (getenv('KASMATE_PAYMENT_PROOF_DIR') ?: ''));
    if ($configured !== '') return rtrim($configured, "\\/");

    return dirname(__DIR__, 3) . DIRECTORY_SEPARATOR . 'private' . DIRECTORY_SEPARATOR . 'payment-proofs';
}

function paymentProofPath(string $fileName): ?string
{
    if ($fileName === '' || basename($fileName) !== $fileName) return null;
    $path = paymentProofDirectory() . DIRECTORY_SEPARATOR . $fileName;
    return is_file($path) ? $path : null;
}
