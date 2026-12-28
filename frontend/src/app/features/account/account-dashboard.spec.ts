import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { UiConfirmService, UiToastService } from '../../shared/ui';
import { AccountDashboardComponent } from './account-dashboard.component';

describe('Deleting the account', () => {
  it('says why it is refused', async () => {
    TestBed.configureTestingModule({
      imports: [AccountDashboardComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    spyOn(TestBed.inject(UiConfirmService), 'ask').and.resolveTo(true);
    const error = spyOn(TestBed.inject(UiToastService), 'error');
    const page = TestBed.createComponent(AccountDashboardComponent).componentInstance;

    await page.deleteAccount();
    TestBed.inject(HttpTestingController)
      .expectOne((r) => r.method === 'DELETE' && r.url.endsWith('/auth/personal-data'))
      .flush({ message: 'An account with orders cannot be deleted here.' }, { status: 400, statusText: 'Bad Request' });

    expect(error).toHaveBeenCalledOnceWith('An account with orders cannot be deleted here.');
    expect(page.busy()).toBeFalse();
  });
});
