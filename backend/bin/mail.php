<?php
declare(strict_types=1);

use Interaction\Services;
use Interaction\Support\{Config, Secrets};

require dirname(__DIR__).'/vendor/autoload.php';

ini_set('zend.exception_ignore_args', '1');
ini_set('display_errors', '0');
umask(0077);
if (!in_array(array_slice($argv, 1), [['--work'], ['--once']], true)) {
    fwrite(STDERR, "Usage: php bin/mail.php --work|--once\n");
    exit(2);
}

try {
    $config = Config::load();
    $codes = (new Services($config))->codes;
    $domain = (string) parse_url($config->origin, PHP_URL_HOST);
    $box = getenv('IP_MAILBOX');
    if ($config->production) {
        if ($box || str_ends_with($domain, '.invalid') || !function_exists('mail') || ini_get('mail.log')) {
            throw new RuntimeException('Check production mail configuration');
        }
    } else {
        // This is a private development sink. Never deliver test mail to external recipients.
        if (!$box || !str_starts_with($box, '/') || (!is_dir($box) && !mkdir($box, 0700)) ||
            realpath($box) !== $box || (fileperms($box) & 0077) !== 0 || fileowner($box) !== posix_geteuid() ||
            str_starts_with($box.'/', dirname(__DIR__).'/public/')) {
            throw new RuntimeException('Use a private local mailbox outside the web root');
        }
    }
    $deliver = static function (string $address, string $purpose, #[SensitiveParameter] string $code, string $locale)
        use ($domain, $config, $box): bool {
        $reset = $purpose === 'reset';
        $subject = 'Interaction Platform - '.($reset ? 'Password reset / Zmiana hasla' : 'Email verification / Weryfikacja adresu');
        $body = $locale === 'pl'
            ? ($reset ? 'Kod do zmiany hasła' : 'Kod do potwierdzenia adresu e-mail').
                "\n\n$code\n\nKod jest ważny do 15 minut. Nie udostępniaj go nikomu. Jeśli to nie Ty, zignoruj tę wiadomość."
            : ($reset ? 'Your password reset code' : 'Your email verification code').
                "\n\n$code\n\nValid for up to 15 minutes. Never share this code. If you did not request it, ignore this email.";
        if ($config->production) {
            return @mail($address, $subject, $body, [
                'From' => "Interaction Platform <no-reply@$domain>",
                'Content-Type' => 'text/plain; charset=UTF-8',
                'Content-Transfer-Encoding' => '8bit',
            ]);
        }
        $file = fopen($box.'/'.Secrets::id().'.eml', 'xb');
        if (!$file) return false;
        $mail = "To: $address\nSubject: $subject\n\n$body\n";
        try { return fwrite($file, $mail) === strlen($mail); }
        finally { fclose($file); }
    };

    do {
        if (!$config->production) {
            foreach (glob($box.'/*.eml') ?: [] as $message) {
                if (preg_match('/^[a-f0-9]{32}\.eml$/D', basename($message)) && filemtime($message) < time() - 900) {
                    unlink($message);
                }
            }
        }
        for ($count = 0; $count < 50 && $codes->dispatch($deliver); $count++) {}
        if ($argv[1] === '--once') break;
        sleep(2);
    } while (true);
} catch (Throwable) {
    fwrite(STDERR, "Mail worker unavailable. Check the service and private transport configuration.\n");
    exit(1);
}
