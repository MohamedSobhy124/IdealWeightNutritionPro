import { IMAGE_CONFIG, IMAGE_LOADER, ImageLoaderConfig } from '@angular/common';
import { Provider } from '@angular/core';
import { environment } from '../../../environments/environment';

/** The sizes the API makes (SmallPictures.Widths). Any other width gets the original back. */
export const PICTURE_WIDTHS = [160, 320, 480, 640, 960, 1280];

const MEDIA = /^\/images\/[^?#]+\.(jpe?g|png|webp)$/i;

/** Address of a copy at least `pixels` wide. Pictures the API does not hold keep their address. */
export function pictureAtLeast(url: string, pixels: number): string {
  const base = environment.legacyAssetsBaseUrl?.replace(/\/$/, '') ?? '';
  const path = base && url.startsWith(base) ? url.slice(base.length) : url;
  if (!MEDIA.test(path)) return url;
  const width = PICTURE_WIDTHS.find((w) => w >= pixels) ?? PICTURE_WIDTHS[PICTURE_WIDTHS.length - 1];
  return `${url}?w=${width}`;
}

/** All sizes, for a picture whose width follows the screen. Null when there is only one. */
export function pictureSet(url: string): string | null {
  if (pictureAtLeast(url, 1) === url) return null;
  return PICTURE_WIDTHS.map((w) => `${pictureAtLeast(url, w)} ${w}w`).join(', ');
}

/** Gives every `ngSrc` picture the sizes above; the browser takes the one that fits. */
export function providePictureSizes(): Provider[] {
  return [
    {
      provide: IMAGE_LOADER,
      useValue: (config: ImageLoaderConfig) =>
        config.width ? pictureAtLeast(config.src, config.width) : config.src,
    },
    { provide: IMAGE_CONFIG, useValue: { breakpoints: PICTURE_WIDTHS } },
  ];
}
