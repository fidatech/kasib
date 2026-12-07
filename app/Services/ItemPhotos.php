<?php

namespace App\Services;

use App\Exceptions\UserError;
use App\Models\Item;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\Storage;

/**
 * The picture of an item: kept in the business's own folder, outside the public folder, as a
 * picture of at most 800 points and a small one of 240 for the till and the apps.
 */
class ItemPhotos
{
    public const SIZE = 800;

    public const THUMB = 240;

    public static function store(Item $item, UploadedFile $file): void
    {
        $image = self::load($file->getRealPath());
        $base = 'items/'.tenant()->id.'/'.$item->id.'-'.time();
        Storage::disk('local')->put($base.'.jpg', self::jpeg(self::fit($image, self::SIZE), 84));
        Storage::disk('local')->put($base.'-thumb.jpg', self::jpeg(self::fit($image, self::THUMB), 80));
        imagedestroy($image);
        self::forget($item);
        $item->forceFill(['image' => $base.'.jpg'])->save();
    }

    public static function forget(Item $item): void
    {
        if ($item->image) {
            Storage::disk('local')->delete([$item->image, self::thumbPath($item->image)]);
        }
        $item->forceFill(['image' => null])->saveQuietly();
    }

    public static function thumbPath(string $path): string
    {
        return preg_replace('/\.jpg$/', '-thumb.jpg', $path);
    }

    /** A picture in a jpeg of at most so many points on its long side, for sending to the reader of photos. */
    public static function small(string $path, int $size): string
    {
        $image = self::load($path);
        $out = self::jpeg(self::fit($image, $size), 82);
        imagedestroy($image);

        return $out;
    }

    /** @return \GdImage */
    private static function load(string $path)
    {
        $data = @file_get_contents($path);
        $image = $data === false ? false : @imagecreatefromstring($data);
        if (! $image) {
            throw new UserError(__('This picture could not be read. Use a JPG, PNG or WEBP photo.'));
        }
        // photos from phones stand the right way up
        if (function_exists('exif_read_data') && str_starts_with($data, "\xFF\xD8")) {
            $exif = @exif_read_data($path);
            $turn = [3 => 180, 6 => -90, 8 => 90][(int) ($exif['Orientation'] ?? 1)] ?? 0;
            if ($turn) {
                $image = imagerotate($image, $turn, 0);
            }
        }

        return $image;
    }

    /** @param \GdImage $image @return \GdImage */
    private static function fit($image, int $size)
    {
        $w = imagesx($image);
        $h = imagesy($image);
        $scale = min(1, $size / max($w, $h));
        $nw = max(1, (int) round($w * $scale));
        $nh = max(1, (int) round($h * $scale));
        $out = imagecreatetruecolor($nw, $nh);
        imagefill($out, 0, 0, imagecolorallocate($out, 255, 255, 255));
        imagecopyresampled($out, $image, 0, 0, 0, 0, $nw, $nh, $w, $h);

        return $out;
    }

    /** @param \GdImage $image */
    private static function jpeg($image, int $quality): string
    {
        ob_start();
        imagejpeg($image, null, $quality);
        $data = (string) ob_get_clean();
        imagedestroy($image);

        return $data;
    }
}
