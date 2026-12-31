import type { CampaignState } from '../utils/campaign-status';

export interface AdminComboOfferListItem {
  id: number;
  name: string;
  nameAr?: string;
  description?: string;
  imageUrl: string;
  comboPrice: number;
  originalPrice: number;
  /** What the contents cost today when bought one by one. */
  normalPrice: number;
  savingsPercent: number;
  startDate: string;
  endDate: string;
  itemCount: number;
  inStock: boolean;
  isActive: boolean;
  isDeleted?: boolean;
  state: CampaignState;
}

export interface AdminComboOfferItem {
  id: number;
  productId: number;
  productVariantId?: number;
  productTitle: string;
  productTitleAr?: string | null;
  /** "Flavour: Chocolate / Size: 2 kg" when the item is one variant of the product. */
  variantName?: string;
  variantNameAr?: string;
  imageUrl?: string;
  /** Today's price of one piece outside the combo. */
  normalPrice?: number;
  quantity: number;
  isRequired: boolean;
  displayOrder: number;
}

export interface AdminComboOfferImage {
  id: number;
  imageUrl: string;
  displayOrder: number;
  imageInfo?: string;
}

export interface UpdateAdminComboOfferItemRequest {
  quantity: number;
  displayOrder: number;
  isRequired: boolean;
}

export interface AdminComboOfferDetail {
  id: number;
  name: string;
  nameAr?: string;
  description?: string;
  descriptionAr?: string;
  imageUrl: string;
  comboPrice: number;
  startDate: string;
  endDate: string;
  minimumQuantity: number;
  maximumQuantity?: number;
  displayOrder: number;
  allowFreeDelivery?: boolean;
  freeDeliveryMinimumAmount?: number;
  isActive: boolean;
  isDeleted?: boolean;
  state: CampaignState;
  items: AdminComboOfferItem[];
  images: AdminComboOfferImage[];
}

export interface UpsertAdminComboOfferRequest {
  name: string;
  nameAr: string;
  description?: string;
  descriptionAr?: string;
  imageUrl: string;
  comboPrice: number;
  startDate: string;
  endDate: string;
  minimumQuantity?: number;
  maximumQuantity?: number;
  displayOrder?: number;
  allowFreeDelivery?: boolean;
  freeDeliveryMinimumAmount?: number;
  isActive: boolean;
}

export interface AddAdminComboOfferItemRequest {
  productId: number;
  productVariantId?: number;
  quantity: number;
  isRequired: boolean;
}
