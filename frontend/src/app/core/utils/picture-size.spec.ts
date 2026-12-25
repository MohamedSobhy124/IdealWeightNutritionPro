import { IMAGE_LOADER } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { PICTURE_WIDTHS, pictureAtLeast, pictureSet, providePictureSizes } from './picture-size';

describe('picture sizes', () => {
  const base = environment.legacyAssetsBaseUrl.replace(/\/$/, '');

  it('asks for the first size that is wide enough, and never for another one', () => {
    expect(pictureAtLeast('/images/a.jpg', 1)).toBe('/images/a.jpg?w=160');
    expect(pictureAtLeast('/images/a.jpg', 161)).toBe('/images/a.jpg?w=320');
    expect(pictureAtLeast(`${base}/Images/Products/مكمل 1.PNG`, 5000)).toBe(`${base}/Images/Products/مكمل 1.PNG?w=1280`);
  });

  it('leaves everything the API cannot make smaller alone', () => {
    for (const url of ['', '/images/a.gif', '/images/a.svg', '/images/a.jpg?v=2', '/logo-small.webp', 'https://other.test/images/a.jpg']) {
      expect(pictureAtLeast(url, 100)).toBe(url);
      expect(pictureSet(url)).toBeNull();
    }
  });

  it('lists every size for the browser to choose from', () => {
    expect(pictureSet('/images/a.jpg')!.split(', ').length).toBe(PICTURE_WIDTHS.length);
    expect(pictureSet('/images/a.jpg')).toContain('/images/a.jpg?w=640 640w');
  });

  it('gives ngSrc pictures the same sizes and keeps the original as the fallback', () => {
    TestBed.configureTestingModule({ providers: [providePictureSizes()] });
    const load = TestBed.inject(IMAGE_LOADER);
    expect(load({ src: '/images/a.jpg', width: 240 })).toBe('/images/a.jpg?w=320');
    expect(load({ src: '/images/a.jpg' })).toBe('/images/a.jpg');
  });
});
