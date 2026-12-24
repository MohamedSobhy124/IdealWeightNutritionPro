import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AdminProductDetailComponent } from './products/admin-product-detail.component';

const url = `${environment.apiBaseUrl}/admin/products/7`;
const variant = (id: number, stockQuantity: number) => ({ id, price: 50, stockQuantity, minimumStockAlert: 5, isDeleted: false });
const product = (stockQuantity: number, variants: ReturnType<typeof variant>[] = []) => ({
  id: 7, title: 'Whey', titleAr: 'واي', slug: 'whey', imageUrl: '', description: 'd', descriptionAr: 'd', categoryId: 1,
  price: 50, listPrice: 50, stockQuantity, productType: variants.length ? 'Variable' : 'Simple', variants, options: [], images: [],
});

describe('Admin product stock', () => {
  let http: HttpTestingController;

  function open(loaded: ReturnType<typeof product>) {
    TestBed.configureTestingModule({
      imports: [AdminProductDetailComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ id: 7 }) } } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const component = TestBed.createComponent(AdminProductDetailComponent).componentInstance;
    component.ngOnInit();
    http.expectOne(url).flush(loaded);
    return component;
  }

  it('leaves stock out of the save when it was not edited', () => {
    const component = open(product(10));
    component.title = 'Whey 2';
    component.save();
    const body = http.expectOne((r) => r.method === 'PUT').request.body;
    expect(body.title).toBe('Whey 2');
    expect('stockQuantity' in body).toBeFalse();
  });

  it('shows the real count after a conflict and keeps the other edits', () => {
    const component = open(product(10));
    component.title = 'Whey 2';
    component.stockQuantity = 15;
    component.save();
    const save = http.expectOne((r) => r.method === 'PUT');
    expect(save.request.body.stockQuantity).toBe(15);
    expect(save.request.body.expectedStockQuantity).toBe(10);
    save.flush({ message: 'x' }, { status: 409, statusText: 'Conflict' });
    http.expectOne(url).flush(product(7));

    expect(component.stockQuantity).toBe(7);
    expect(component.title).toBe('Whey 2');
    expect(component.fieldError('pd-stock')).toContain('7');
    expect(component.hasUnsavedChanges()).toBeTrue();

    component.stockQuantity = 12;
    component.save();
    expect(http.expectOne((r) => r.method === 'PUT').request.body.expectedStockQuantity).toBe(7);
  });

  it('follows the same rule for a variant and updates the total', () => {
    const component = open(product(9, [variant(1, 5), variant(2, 4)]));
    const save = () => {
      component.saveVariant(component.variants()[0]);
      return http.expectOne((r) => r.method === 'PUT');
    };
    const untouched = save();
    expect('stockQuantity' in untouched.request.body).toBeFalse();
    untouched.flush(variant(1, 3));
    expect(component.product()!.stockQuantity).toBe(7);

    component.variants()[0].stockQuantity = 8;
    const edited = save();
    expect(edited.request.body.expectedStockQuantity).toBe(3);
    edited.flush({ message: 'x' }, { status: 409, statusText: 'Conflict' });
    http.expectOne(url).flush(product(6, [variant(1, 2), variant(2, 4)]));
    expect(component.variants()[0].stockQuantity).toBe(2);
  });
});
