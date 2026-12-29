import { City } from '../models/checkout.models';

/** "Al Ain (Abu Dhabi)". Without the emirate when the city has the same name: "Dubai", not "Dubai (Dubai)". */
export function cityLabel(city: Pick<City, 'name' | 'nameAr' | 'emirate'>, shownName: string): string {
  const same = (value: string) => value.trim().toLowerCase();
  return !city.emirate || same(city.emirate) === same(city.name) ? shownName : `${shownName} (${city.emirate})`;
}
