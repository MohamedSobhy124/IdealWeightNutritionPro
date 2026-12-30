export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface ProductListResult extends PagedResult<ProductListItem> {
  /** No product has every searched word: these are the closest ones. Older API builds omit it. */
  closestMatches?: boolean;
}

export interface ProductListItem {
  id: number;
  slug: string;
  title: string;
  titleAr: string;
  price: number;
  listPrice: number;
  inStock: boolean;
  imageUrl: string;
  categoryId?: number;
  categoryName?: string;
  brandId?: number;
  brandName?: string;
  /** Older API builds omit it: the English name is shown then. */
  brandNameAr?: string | null;
  isNew: boolean;
  isTrending: boolean;
  displayVariantId?: number | null;
  productType?: string;
  /** Approved-review average (0 = no reviews). Older API builds omit it. */
  averageRating?: number;
  reviewCount?: number;
  /** Units in stock for the displayed item. */
  stockQuantity?: number;
  /** Second gallery image for the card's hover swap. */
  secondImageUrl?: string | null;
  /** First option (e.g. flavour) with up to 4 values, for chips on cards. */
  optionPreview?: ProductOptionPreview | null;
}

export interface ProductOptionValue {
  id: number;
  value: string;
  valueAr: string;
}

export interface ProductOption {
  id: number;
  name: string;
  nameAr: string;
  values: ProductOptionValue[];
}

export interface ProductVariant {
  id: number;
  sku?: string;
  price: number;
  listPrice?: number;
  stockQuantity: number;
  imageUrl?: string;
  optionValueIds: number[];
}

export interface ProductDetail {
  id: number;
  slug: string;
  title: string;
  titleAr: string;
  description: string;
  descriptionAr: string;
  suggestedUse?: string;
  suggestedUseAr?: string;
  healthNotes?: string;
  healthNotesAr?: string;
  specification?: string;
  specificationAr?: string;
  price: number;
  listPrice: number;
  inStock: boolean;
  stockQuantity: number;
  productType: string;
  imageUrls: string[];
  /** Pictures of the nutrition facts, apart from the product photos. */
  infoImageUrls?: string[];
  category?: Category;
  brand?: Brand;
  isNew: boolean;
  isTrending: boolean;
  allowFreeDelivery?: boolean;
  freeDeliveryMinimumAmount?: number;
  options: ProductOption[];
  variants: ProductVariant[];
}

export interface Category {
  id: number;
  name: string;
  nameAr: string;
  imageUrl?: string;
}

export interface Brand {
  id: number;
  name: string;
  nameAr: string;
  imageUrl?: string;
}

export interface ProductQuery {
  search?: string;
  categoryId?: number;
  brandId?: number;
  availability?: string;
  /** Inclusive bounds on the displayed price (AED). */
  minPrice?: number;
  maxPrice?: number;
  sortBy?: string;
  page?: number;
  pageSize?: number;
}

export interface CategoryProductSection {
  category: Category;
  products: ProductListItem[];
}

export interface ProductOptionPreview {
  name: string;
  nameAr: string;
  values: { value: string; valueAr: string }[];
  totalValues: number;
}
