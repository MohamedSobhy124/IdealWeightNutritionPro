import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../environments/environment';

/** The last email to newsletter subscribers about one flash sale or combo. */
export interface AdminAnnouncement {
  /** `stopped`: the server went down before every email was sent. */
  status: 'sending' | 'sent' | 'stopped';
  startedAt: string;
  /** Known once sending has begun. */
  recipients?: number;
  sent: number;
  failed: number;
}

export type AnnouncedOffer = 'flash-sales' | 'combo-offers';

@Injectable({ providedIn: 'root' })
export class AdminAnnouncementService {
  private readonly http = inject(HttpClient);

  /** Null when this offer was never announced. */
  get(offer: AnnouncedOffer, id: number) {
    return this.http.get<AdminAnnouncement | null>(this.url(offer, id), { withCredentials: true });
  }

  /** The emails are sent in the background; ask `get` how far it is. */
  send(offer: AnnouncedOffer, id: number) {
    return this.http.post<AdminAnnouncement>(this.url(offer, id), {}, { withCredentials: true });
  }

  private url(offer: AnnouncedOffer, id: number): string {
    return `${environment.apiBaseUrl}/admin/${offer}/${id}/announcement`;
  }
}
