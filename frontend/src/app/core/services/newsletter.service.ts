import { Injectable, inject } from '@angular/core';

import { HttpClient } from '@angular/common/http';

import { environment } from '../../../environments/environment';

import {

  NewsletterSubscribeResponse,

  NewsletterStatusResponse,

  NewsletterSubscription,

  NewsletterUnsubscribeRequest,

  NewsletterUnsubscribeResponse,

} from '../models/newsletter.models';
import { ListQuery, PagedList, listParams } from '../utils/list-query';



@Injectable({ providedIn: 'root' })

export class NewsletterService {

  private readonly http = inject(HttpClient);

  private readonly baseUrl = environment.apiBaseUrl;



  subscribe(email?: string, source = 'Storefront') {

    return this.http.post<NewsletterSubscribeResponse>(

      `${this.baseUrl}/newsletter/subscribe`,

      { email, source },

      { withCredentials: true }

    );

  }



  /** Whether the signed-in customer's own address is subscribed. */

  getStatus() {

    return this.http.get<NewsletterStatusResponse>(`${this.baseUrl}/newsletter/status`, { withCredentials: true });

  }



  /** The signed-in customer's own address stops at once; any other gets an email with a link. */

  unsubscribe(body: NewsletterUnsubscribeRequest) {

    return this.http.post<NewsletterUnsubscribeResponse>(

      `${this.baseUrl}/newsletter/unsubscribe`,

      body,

      { withCredentials: true }

    );

  }



  listAdmin(status = 'all', query: ListQuery = {}) {

    return this.http.get<PagedList<NewsletterSubscription>>(`${this.baseUrl}/admin/newsletter`, {

      params: listParams(query, { status }),

      withCredentials: true,

    });

  }



  toggleActive(id: number) {

    return this.http.post(`${this.baseUrl}/admin/newsletter/${id}/toggle`, {}, {

      withCredentials: true,

    });

  }



  delete(id: number) {

    return this.http.delete(`${this.baseUrl}/admin/newsletter/${id}`, { withCredentials: true });

  }



  exportActive() {

    return this.http.get(`${this.baseUrl}/admin/newsletter/export`, {

      responseType: 'blob',

      withCredentials: true,

    });

  }

}

