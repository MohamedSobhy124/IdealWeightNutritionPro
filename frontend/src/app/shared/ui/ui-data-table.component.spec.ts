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
