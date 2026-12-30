import { TestBed } from '@angular/core/testing';
import { UiDataTableComponent } from './ui-data-table.component';

/** SEC-09: the same cells as CsvText in the API. */
describe('Table export', () => {
  it('never writes a cell that Excel would run as a formula', () => {
    TestBed.configureTestingModule({ imports: [UiDataTableComponent] });
    const cell = (value: string) => TestBed.createComponent(UiDataTableComponent).componentInstance['csvCell'](value);
    expect(cell('=HYPERLINK("x")')).toBe(`"'=HYPERLINK(""x"")"`);
    expect(cell('  =1+1')).toBe(`"'  =1+1"`);
    expect(cell('@SUM(A1)')).toBe(`"'@SUM(A1)"`);
    expect(cell('+971 50 000 0000')).toBe('"+971 50 000 0000"');
    expect(cell('-12.50')).toBe('"-12.50"');
    expect(cell('Whey, 2kg')).toBe('"Whey, 2kg"');
  });
});

describe('Table filter', () => {
  it('finds rows in other spellings and word orders, and still by the exact text', () => {
    TestBed.configureTestingModule({ imports: [UiDataTableComponent] });
    const fixture = TestBed.createComponent(UiDataTableComponent);
    fixture.componentRef.setInput('columns', [
      { key: 'name', header: 'Name', searchText: (row: Record<string, unknown>) => `${row['name']} ${row['nameAr']}` },
      { key: 'phone', header: 'Phone' },
      { key: 'secret', header: '', noExport: true },
    ]);
    fixture.componentRef.setInput('rows', [
      { id: 1, name: 'Whey Pack 20%', nameAr: 'باقة واى', phone: '+971 50-111', secret: 'hidden' },
      { id: 2, name: 'Amino Pack', nameAr: 'باقة امينو', phone: null, secret: 'hidden' },
    ]);
    fixture.detectChanges();
    const table = fixture.componentInstance;
    const find = (term: string) => {
      table['search'].set(term);
      return table['filteredRows']().map((row) => (row as { id: number }).id);
    };

    expect(find('واي باقه')).toEqual([1]);
    expect(find('أمينو')).toEqual([2]);
    expect(find('pack amino')).toEqual([2]);
    expect(find('whey 971')).toEqual([1]);
    expect(find('%')).toEqual([1]);
    expect(find('50-1')).toEqual([1]);
    expect(find('whey amino')).toEqual([]);
    expect(find('hidden')).toEqual([]);
    expect(find('  ')).toEqual([1, 2]);
  });
});
