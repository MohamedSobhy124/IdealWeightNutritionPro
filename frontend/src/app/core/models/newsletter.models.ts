export interface NewsletterSubscription {
  id: number;
  email: string;
  subscribedDate: string;
  isActive: boolean;
  unsubscribedDate?: string | null;
  source?: string | null;
}

export interface NewsletterSubscribeResponse {
  message: string;
}

export interface NewsletterStatusResponse {
  isSubscribed: boolean;
}

export interface NewsletterUnsubscribeResponse {
  message: string;
  /** Nothing changed yet: a link was sent to the address. */
  confirmationSent: boolean;
}

export interface NewsletterUnsubscribeRequest {
  email?: string;
  /** From the link in the email. */
  token?: string;
}
