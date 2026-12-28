import type { CampaignState } from '../utils/campaign-status';

export interface AdminFlashSaleListItem {
  id: number;
  name: string;
  nameAr?: string;
  description?: string;
  imageUrl: string;
  startDate: string;
  endDate: string;
  itemCount: number;
  isActive: boolean;
  isDeleted?: boolean;
  state: CampaignState;
}

export interface AdminFlashSaleItem {
  id: number;
  productId: number;
  productVariantId?: number;
  productTitle: string;
  productTitleAr?: string | null;
  /** "Flavour: Chocolate / Size: 2 kg" when the item is one variant of the product. */
  variantName?: string;
  variantNameAr?: string;
  /** Today's price outside the sale. */
  normalPrice?: number;
  flashSalePrice: number;
  flashSaleQuantity: number;
}

export interface AdminFlashSaleDetail {
  id: number;
  name: string;
  nameAr?: string;
  description?: string;
  descriptionAr?: string;
  imageUrl: string;
  startDate: string;
  endDate: string;
  isActive: boolean;
  isDeleted?: boolean;
  state: CampaignState;
  items: AdminFlashSaleItem[];
}

export interface UpsertAdminFlashSaleRequest {
  name: string;
  nameAr: string;
  description?: string;
  descriptionAr?: string;
  imageUrl: string;
  startDate: string;
  endDate: string;
  isActive: boolean;
}

export interface AddAdminFlashSaleItemRequest {
  productId: number;
  productVariantId?: number;
  flashSalePrice: number;
  flashSaleQuantity: number;
}
