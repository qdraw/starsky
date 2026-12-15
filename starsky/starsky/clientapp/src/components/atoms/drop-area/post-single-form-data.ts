import { IConnectionDefault } from "../../../interfaces/IConnectionDefault";
import { IExifStatus } from "../../../interfaces/IExifStatus";
import { IFileIndexItem, newIFileIndexItem } from "../../../interfaces/IFileIndexItem";
import FetchPost from "../../../shared/fetch/fetch-post";
import { ChunkThresholdBytes, MaxFileSizeBytes, PostChunkedFile } from "./post-chunked-file";

const CastFileIndexItem = (element: {
  fileHash: string;
  filePath: string;
  fileName: string;
  status: IExifStatus;
}): IFileIndexItem => {
  const uploadFileObject = newIFileIndexItem();
  uploadFileObject.fileHash = element.fileHash;
  uploadFileObject.filePath = element.filePath;
  uploadFileObject.isDirectory = false;
  uploadFileObject.fileName = element.fileName;
  uploadFileObject.lastEdited = new Date().toISOString();
  uploadFileObject.status = element.status;
  return uploadFileObject;
};

export function PostSingleFormData(
  endpoint: string,
  folderPath: string | undefined,
  inputFilesList: File[],
  index: number,
  outputUploadFilesList: IFileIndexItem[],
  callBackWhenReady: (result: IFileIndexItem[]) => void,
  setNotificationStatus: React.Dispatch<React.SetStateAction<string>>
) {
  const formData = new FormData();

  if (inputFilesList.length === index) {
    setNotificationStatus("");
    callBackWhenReady(outputUploadFilesList);
    return;
  }

  setNotificationStatus(
    `Uploading ${index + 1}/${inputFilesList.length} ${inputFilesList[index].name}`
  );

  if (inputFilesList[index].size > MaxFileSizeBytes) {
    outputUploadFilesList.push({
      filePath: inputFilesList[index].name,
      fileName: inputFilesList[index].name,
      status: IExifStatus.ServerError
    } as IFileIndexItem);
    next(
      endpoint,
      folderPath,
      inputFilesList,
      index,
      outputUploadFilesList,
      callBackWhenReady,
      setNotificationStatus
    );
    return;
  }

  // Proxies like Cloudflare limit a single request to 100 MB, so send big files in chunks
  const request =
    inputFilesList[index].size > ChunkThresholdBytes
      ? PostChunkedFile(endpoint, folderPath, inputFilesList[index], (chunk, total) =>
          setNotificationStatus(
            `Uploading ${index + 1}/${inputFilesList.length} ${inputFilesList[index].name} (part ${chunk}/${total})`
          )
        )
      : FetchPost(endpoint, appendFile(formData, inputFilesList[index]), "post", {
          to: folderPath
        });

  void request.then((response) => {
    new ProcessResponse(endpoint).Run(
      response,
      folderPath,
      inputFilesList,
      index,
      outputUploadFilesList,
      callBackWhenReady,
      setNotificationStatus
    );
  });
}

function appendFile(formData: FormData, file: File): FormData {
  formData.append("file", file);
  return formData;
}

class ProcessResponse {
  private readonly endpoint: string;

  constructor(endpoint: string) {
    this.endpoint = endpoint;
  }

  public Run(
    response: IConnectionDefault,
    folderPath: string | undefined,
    inputFilesList: File[],
    index: number,
    outputUploadFilesList: IFileIndexItem[],
    callBackWhenReady: (result: IFileIndexItem[]) => void,
    setNotificationStatus: React.Dispatch<React.SetStateAction<string>>
  ) {
    // When data is failed (error answers can be a plain string or an object instead of a list)
    if (!response.data || !Array.isArray(response.data)) {
      outputUploadFilesList.push({
        filePath: inputFilesList[index].name,
        fileName: inputFilesList[index].name,
        status: IExifStatus.ServerError
      } as IFileIndexItem);

      next(
        this.endpoint,
        folderPath,
        inputFilesList,
        index,
        outputUploadFilesList,
        callBackWhenReady,
        setNotificationStatus
      );
      return;
    }

    // Success
    const dataArr = response.data as {
      fileIndexItem?: IFileIndexItem;
      filePath?: string;
      fileHash?: string;
      status: IExifStatus;
    }[];
    for (const dataItem of dataArr) {
      if (!dataItem) {
        outputUploadFilesList.push({
          filePath: inputFilesList[index].name,
          fileName: inputFilesList[index].name,
          status: IExifStatus.ServerError
        } as IFileIndexItem);
      } else if (dataItem.fileIndexItem && dataItem.status !== IExifStatus.Ok) {
        outputUploadFilesList.push(CastFileIndexItem(dataItem.fileIndexItem));
      } else if (!dataItem.fileIndexItem && dataItem.status !== IExifStatus.Ok) {
        // when `/import` already existing item
        outputUploadFilesList.push({
          filePath: dataItem.filePath,
          fileName: inputFilesList[index].name,
          isDirectory: false,
          fileHash: dataItem.fileHash,
          status: dataItem.status
        } as IFileIndexItem);
      } else if (dataItem.fileIndexItem) {
        dataItem.fileIndexItem.lastEdited = new Date().toISOString();
        outputUploadFilesList.push(dataItem.fileIndexItem);
      }
    }

    next(
      this.endpoint,
      folderPath,
      inputFilesList,
      index,
      outputUploadFilesList,
      callBackWhenReady,
      setNotificationStatus
    );
  }
}

function next(
  endpoint: string,
  folderPath: string | undefined,
  inputFilesList: File[],
  index: number,
  outputUploadFilesList: IFileIndexItem[],
  callBackWhenReady: (result: IFileIndexItem[]) => void,
  setNotificationStatus: React.Dispatch<React.SetStateAction<string>>
): void {
  index++;
  PostSingleFormData(
    endpoint,
    folderPath,
    inputFilesList,
    index,
    outputUploadFilesList,
    callBackWhenReady,
    setNotificationStatus
  );
}
