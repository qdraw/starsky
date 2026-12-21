import { SortType } from "./IArchive";
import { IExifStatus } from "./IExifStatus";
import { IFileIndexItem } from "./IFileIndexItem";

export enum PageType {
  Loading = "Loading",
  Archive = "Archive",
  DetailView = "DetailView",
  Search = "Search",
  ApplicationException = "ApplicationException",
  NotFound = "NotFound",
  Unauthorized = "Unauthorized",
  /** logged in, but not a member of this tenant */
  NoAccess = "NoAccess",
  Trash = "Trash"
}

export interface IRelativeObjects {
  nextFilePath: string;
  prevFilePath: string;
  nextHash: string;
  prevHash: string;
  args: Array<string>;
}

export function newIRelativeObjects(): IRelativeObjects {
  return {
    nextFilePath: "",
    prevFilePath: "",
    nextHash: "",
    prevHash: "",
    args: new Array<string>()
  };
}

export interface IDetailView {
  breadcrumb: [];
  pageType: PageType;
  fileIndexItem: IFileIndexItem;
  /** sub path of the .mov when this is an iOS Live Photo, detected by the backend */
  livePhotoVideoPath?: string;
  relativeObjects: IRelativeObjects;
  subPath: string;
  colorClassActiveList: Array<number>;
  lastUpdated?: Date;
  isReadOnly: boolean;
  collections?: boolean;
  dateCache: number;
  status: IExifStatus;
  sort?: SortType;
}

export function newDetailView(): IDetailView {
  return { pageType: PageType.DetailView } as IDetailView;
}
