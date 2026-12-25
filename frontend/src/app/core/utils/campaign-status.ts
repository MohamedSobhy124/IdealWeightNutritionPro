import type { UiBadgeVariant } from '../../shared/ui/ui-badge.component';

/** Where a dated, switchable campaign (promo code, flash sale, combo offer) stands right now, by the server's clock. */
export type CampaignState = 'live' | 'scheduled' | 'ended' | 'off';

export const CAMPAIGN_VARIANT: Record<CampaignState, UiBadgeVariant> = {
  live: 'success',
  scheduled: 'info',
  ended: 'neutral',
  off: 'neutral',
};

/** Tab order for campaign lists; `all` shows everything that was not deleted. */
export const CAMPAIGN_TABS = ['live', 'scheduled', 'ended', 'off', 'all', 'deleted'] as const;
export type CampaignTab = (typeof CAMPAIGN_TABS)[number];
