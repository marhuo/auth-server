import type { KeysetPagedListDto, KeysetPagedListRequest } from '#lib/api/generated/index.js';

export interface Pageable {
	// 1 on the first page; counted here, the backend has no page numbers.
	readonly pageNumber: number;
	readonly hasPrevious: boolean;
	readonly hasNext: boolean;
	get loading(): boolean;
	next(): void;
	previous(): void;
	setPageSize(pageSize: number): void;
	setSearchTerm(term: string): void;
}

// Keyset paging: a page is fetched with "after" = the previous page's nextCursor. The cursors of the
// pages before the current one are kept, so that "previous" can go back.
export abstract class PagedListBase<TItem> implements Pageable {
	private _items = $state<TItem[]>([]);
	get items() {
		return this._items;
	}

	private _pageSize = $state(20);
	get pageSize() {
		return this._pageSize;
	}

	private _hasPrevious = $state(false);
	get hasPrevious() {
		return this._hasPrevious;
	}

	private _hasNext = $state(false);
	get hasNext() {
		return this._hasNext;
	}

	private _loading = $state(false);
	get loading() {
		return this._loading;
	}

	private _searchTerm = $state('');
	get searchTerm() {
		return this._searchTerm;
	}

	private _currentPageCursor: string | null = null;
	protected get currentPageCursor() {
		return this._currentPageCursor;
	}

	private _previousPageCursors = $state<(string | null)[]>([]);
	get pageNumber() {
		return this._previousPageCursors.length + 1;
	}

	private _nextCursor: string | null = null;

	constructor(pageSize?: number) {
		if (pageSize) this._pageSize = pageSize;
	}

	private _requestId = 0;
	private _searchTimer: ReturnType<typeof setTimeout> | undefined;

	load = async () => {
		const requestId = ++this._requestId;
		this._loading = true;
		try {
			const page = await this.fetch();
			if (requestId !== this._requestId) return;
			this._items = page.items;
			this._nextCursor = page.nextCursor;
			this._hasPrevious = page.hasPrevious;
			this._hasNext = page.hasNext;
		} finally {
			if (requestId === this._requestId) this._loading = false;
		}
	};

	protected abstract fetch(): Promise<KeysetPagedListDto<TItem>>;

	next = () => {
		if (this._nextCursor === null) return;
		this._previousPageCursors = [...this._previousPageCursors, this._currentPageCursor];
		this._currentPageCursor = this._nextCursor;
		this.load();
	};

	previous = () => {
		if (this._previousPageCursors.length === 0) return;
		this._currentPageCursor = this._previousPageCursors[this._previousPageCursors.length - 1];
		this._previousPageCursors = this._previousPageCursors.slice(0, -1);
		this.load();
	};

	// Back to the first page, e.g. after an item was added.
	first = () => {
		this.resetToFirstPage();
		this.load();
	};

	setPageSize = (pageSize: number) => {
		this._pageSize = pageSize;
		this.first();
	};

	setSearchTerm = (term: string) => {
		this._searchTerm = term;
		this.resetToFirstPage();
		clearTimeout(this._searchTimer);
		this._searchTimer = setTimeout(() => this.load(), 300);
	};

	private resetToFirstPage() {
		this._currentPageCursor = null;
		this._previousPageCursors = [];
	}
}

type ExtraFields<TRequest> = Omit<TRequest, keyof KeysetPagedListRequest>;

export class PagedList<
	TItem,
	TRequest extends KeysetPagedListRequest = KeysetPagedListRequest
> extends PagedListBase<TItem> {
	private readonly _fetch: (request: TRequest) => Promise<KeysetPagedListDto<TItem>>;
	private readonly _initialValues: ExtraFields<TRequest>;

	constructor(
		fetch: (request: TRequest) => Promise<KeysetPagedListDto<TItem>>,
		initialValues: ExtraFields<TRequest> = {} as ExtraFields<TRequest>,
		pageSize?: number
	) {
		super(pageSize);
		this._fetch = fetch;
		this._initialValues = initialValues;
	}

	protected fetch(): Promise<KeysetPagedListDto<TItem>> {
		return this._fetch({
			...this._initialValues,
			after: this.currentPageCursor,
			pageSize: this.pageSize,
			searchTerm: this.searchTerm || null
		} as TRequest);
	}
}

// Pages an already loaded array in the browser. The cursor is the index where the page starts.
export class InMemoryPagedList<TItem> extends PagedListBase<TItem> {
	private _all: TItem[];
	private readonly _matches: (item: TItem, term: string) => boolean;

	constructor(all: TItem[], matches: (item: TItem, term: string) => boolean, pageSize?: number) {
		super(pageSize);
		this._all = all;
		this._matches = matches;
	}

	setAll = (all: TItem[]) => {
		this._all = all;
		this.first();
	};

	protected fetch(): Promise<KeysetPagedListDto<TItem>> {
		const term = this.searchTerm.trim().toLowerCase();
		const filtered = term ? this._all.filter((item) => this._matches(item, term)) : this._all;

		const start = this.currentPageCursor === null ? 0 : Number(this.currentPageCursor);
		const end = start + this.pageSize;

		return Promise.resolve({
			items: filtered.slice(start, end),
			nextCursor: end < filtered.length ? String(end) : null,
			hasNext: end < filtered.length,
			hasPrevious: start > 0
		});
	}
}
