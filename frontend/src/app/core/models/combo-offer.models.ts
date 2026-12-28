export interface ComboOfferSummary {
  id: number;
  name: string;
  nameAr?: string;
  description?: string;
  descriptionAr?: string;
  imageUrl: string;
  comboPrice: number;
  originalPrice: number;
  savingsPercent: number;
  startDate: string;
  endDate: string;
  productCount: number;
  inStock: boolean;
  allowFreeDelivery?: boolean;
  freeDeliveryMinimumAmount?: number;
}

export interface ComboOfferLineItem {
  productId: number;
  productVariantId?: number;
  title: string;
  titleAr?: string | null;
  slug: string;
  quantity: number;
  isRequired: boolean;
  inStock: boolean;
}

export interface ComboOfferDetail {
  id: number;
  name: string;
  nameAr?: string;
  description?: string;
  descriptionAr?: string;
  imageUrl: string;
  comboPrice: number;
  originalPrice: number;
  savingsPercent: number;
  startDate: string;
  endDate: string;
  maxQuantity: number;
  inStock: boolean;
  allowFreeDelivery?: boolean;
  freeDeliveryMinimumAmount?: number;
  items: ComboOfferLineItem[];
  images?: { imageUrl: string; imageInfo?: string }[];
}
