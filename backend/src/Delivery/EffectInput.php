<?php
declare(strict_types=1);

namespace YoursRemotely\Delivery;

use YoursRemotely\Support\Fault;

final class EffectInput
{
    /** No DNS queries, URL previews or other requests on the service. */
    public static function website(string $url): string
    {
        Fault::require(preg_match('~\Ahttps://((?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63})(?:[/?#](?:[a-z0-9_.\~:/?#@!$&()*+,;=-]|%[a-f0-9]{2})*)?\z~iD', $url, $parts) === 1
            && str_starts_with($url, 'https://') && strlen($parts[1]) <= 253
            && !preg_match('/\.(?:localhost|local|internal|home|lan|arpa|onion|invalid|test|example)\z/i', $parts[1])
            && !preg_match('/%(?:[01][a-f0-9]|7f)/i', $url), field: 'url');
        return $url;
    }

    /** The receiver consumes pixels only. Never transfer a file, an image URL or a decoder instruction. */
    public static function watermark(string $image): string
    {
        Fault::require(preg_match('~\A([1-9][0-9]{0,3})x([1-9][0-9]{0,3}):([A-Za-z0-9+/]+={0,2})\z~D', $image, $parts) === 1
            && (int) $parts[1] <= 1024 && (int) $parts[2] <= 1024, field: 'image');
        $compressed = base64_decode($parts[3], true);
        Fault::require($compressed !== false && strlen($compressed) <= 16384 && base64_encode($compressed) === $parts[3], field: 'image');
        $remaining = 4 * (int) $parts[1] * (int) $parts[2];
        $stream = inflate_init(ZLIB_ENCODING_DEFLATE);
        Fault::require($stream !== false, field: 'image');
        // Feed small blocks to cap peak allocation even for adversarial compression ratios.
        foreach (str_split($compressed, 256) as $block) {
            Fault::require(inflate_get_status($stream) !== ZLIB_STREAM_END, field: 'image');
            $bytes = @inflate_add($stream, $block, ZLIB_SYNC_FLUSH);
            Fault::require($bytes !== false && ($remaining -= strlen($bytes)) >= 0, field: 'image');
        }
        Fault::require($remaining === 0 && inflate_get_status($stream) === ZLIB_STREAM_END
            && inflate_get_read_len($stream) === strlen($compressed), field: 'image');
        return $image;
    }
}
