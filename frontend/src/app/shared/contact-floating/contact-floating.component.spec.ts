import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { ContactFloatingComponent } from './contact-floating.component';

describe('ContactFloatingComponent', () => {
  it('opens the phone app with the store number', () => {
    TestBed.configureTestingModule({
      imports: [ContactFloatingComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(ContactFloatingComponent);
    fixture.detectChanges();
    TestBed.inject(HttpTestingController)
      .expectOne(`${environment.apiBaseUrl}/content/call`)
      .flush({ enabled: true, phoneNumber: '+971 50 000 0000' });
    fixture.detectChanges();

    const link = fixture.nativeElement.querySelector('.floating-call-btn') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('tel:+971500000000');
  });
});
